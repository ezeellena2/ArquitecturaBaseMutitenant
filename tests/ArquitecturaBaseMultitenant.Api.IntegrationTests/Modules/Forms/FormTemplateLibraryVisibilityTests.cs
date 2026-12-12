using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormTemplateLibraryVisibilityTests(ApiFactory factory)
{
    private const string Library = FormsTestData.Forms + "/templates";
    private const string Categories = FormsTestData.Forms + "/template-categories";
    private const string PublishedName = "Visita publicada de la biblioteca";
    private const string UpdatedDraftName = "Cambio de título todavía privado";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Library_serves_only_the_published_snapshot_and_current_copies_in_the_calling_organization()
    {
        var (first, ownId, _) = await FormsTestData.BusinessAsync(factory, "Organización que usa la plantilla");
        using var own = first;
        var (second, foreignId, _) = await FormsTestData.BusinessAsync(factory, "Organización independiente");
        using var other = second;
        var templates = await SeedTemplatesAsync(factory);
        await SeedCopiesAsync(ownId, templates.Published.Id, "Aplicación propia", createRetiredCopy: true);
        await SeedCopiesAsync(foreignId, templates.Published.Id, "Copia de otra organización", createRetiredCopy: false);

        var path = Library + $"?categoryId={templates.Published.CategoryId:D}";
        var page = await own.GetFromJsonAsync<JsonElement>(path, Ct);
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(PublishedName, item.GetProperty("name").GetString());
        Assert.Equal("Relevamiento de prueba", item.GetProperty("description").GetString());
        Assert.Equal("Employees", item.GetProperty("audience").GetString());
        Assert.Equal(1, item.GetProperty("questionCount").GetInt32());
        Assert.Equal(0, item.GetProperty("catalogCount").GetInt32());
        Assert.Equal(1, item.GetProperty("usedIn").GetProperty("count").GetInt32());
        Assert.Equal("Aplicación propia", item.GetProperty("usedIn").GetProperty("name").GetString());
        Assert.DoesNotContain("Copia de otra organización", page.GetRawText(), StringComparison.Ordinal);

        var found = await other.GetFromJsonAsync<JsonElement>($"{Library}/{templates.Published.Id:D}", Ct);
        Assert.Equal(PublishedName, found.GetProperty("name").GetString());
        Assert.Equal("Copia de otra organización", found.GetProperty("usedIn").GetProperty("name").GetString());
        Assert.Equal("Hallazgo", Assert.Single(found.GetProperty("questions").EnumerateArray()).GetProperty("label").GetString());
        Assert.DoesNotContain("Aplicación propia", found.GetRawText(), StringComparison.Ordinal);

        var categories = await own.GetFromJsonAsync<JsonElement>($"{Categories}?search=Inventario%20E22", Ct);
        var category = Assert.Single(categories.GetProperty("items").EnumerateArray());
        Assert.Equal(templates.Published.CategoryId, category.GetProperty("id").GetGuid());
        Assert.Empty((await own.GetFromJsonAsync<JsonElement>($"{Library}?search=privado", Ct)).GetProperty("items").EnumerateArray());
        foreach (var id in new[] { templates.Draft.Id, templates.Retired.Id, Guid.NewGuid() })
        {
            using var unavailable = await own.GetAsync($"{Library}/{id:D}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, unavailable.StatusCode);
            Assert.Equal("Forms.Template.NotFound", (await unavailable.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
    }

    internal static async Task<(FormTemplate Published, FormTemplate Draft, FormTemplate Retired)> SeedTemplatesAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var createdAt = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var actorId = Guid.CreateVersion7();
        var position = await db.Set<FormTemplateCategory>().MaxAsync(category => (int?)category.Position, Ct) ?? 0;
        var visibleCategory = FormTemplateCategory.Create("Inventario E22 publicado", position + 1).Value;
        var hiddenCategory = FormTemplateCategory.Create("Inventario E22 privado", position + 2).Value;
        var published = FormTemplate.Create(PublishedName, visibleCategory.Id).Value;
        var draft = FormTemplate.Create("Plantilla todavía en borrador", hiddenCategory.Id).Value;
        var retired = FormTemplate.Create("Plantilla retirada", hiddenCategory.Id).Value;
        var package = new FormTemplateDraft(PublishedName, "Relevamiento de prueba", "VIS", "Enviar", FormAudience.Employees,
            [new(Guid.CreateVersion7(), FormQuestionType.ShortText, "Hallazgo", false)], [], [], []);
        Assert.True(published.SaveDraft(package.ToPackage(), visibleCategory.Id, null, createdAt).IsSuccess);
        var version = published.Publish(null, "Publicación inicial", actorId, createdAt).Value.VersionToAdd!;
        Assert.True(published.SaveDraft((package with { Name = UpdatedDraftName }).ToPackage(), visibleCategory.Id, version, createdAt).IsSuccess);
        var retiredVersion = retired.Publish(null, "Publicación anterior", actorId, createdAt).Value.VersionToAdd!;
        Assert.True(retired.Retire("Ya no se ofrece", actorId, createdAt).IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(visibleCategory, hiddenCategory, published, draft, retired, version, retiredVersion);
            db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Preparar biblioteca de prueba", createdAt));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (published, draft, retired);
    }

    private async Task SeedCopiesAsync(Guid tenantId, Guid templateId, string name, bool createRetiredCopy)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unit = services.GetRequiredService<IUnitOfWork>();
        var copy = FormDefinition.CreateFromTemplate(name, "LIB", FormDraft.Empty(), templateId, 1).Value;
        var removed = createRetiredCopy
            ? FormDefinition.CreateFromTemplate("Una copia borrada", "BOR", FormDraft.Empty(), templateId, 1).Value : null;
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            db.Add(copy);
            if (removed is not null) db.Add(removed);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        if (removed is null) return;
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            db.Remove(removed);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }
}
