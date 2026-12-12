using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class PlatformFormTemplatesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Categories = "/api/platform/forms/template-categories";
    private const string Category = Categories + "/{id}";
    private const string Templates = "/api/platform/forms/templates";
    private const string Template = Templates + "/{id}";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Categories_are_versioned_ordered_audited_and_require_a_reason()
    {
        var examples = new ContractExampleRecorder("forms-platform-template-library.json");
        await RecordPlatformExamplesAsync(factory, examples);
        if (string.Equals(Environment.GetEnvironmentVariable("FORMS_LIBRARY_PLATFORM_EXAMPLES_WRITE"), "1", StringComparison.Ordinal))
            examples.Publish();
    }

    internal static async Task RecordPlatformExamplesAsync(ApiFactory host, ContractExampleRecorder examples)
    {
        using var client = FormsTestData.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Forms.ManageTemplates], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var first = await CreateCategoryAsync(client, examples, "Logística", "Preparar catálogo");
        var initialVersion = first.Version;
        var second = await CreateCategoryAsync(client, examples, "Mantenimiento", "Preparar catálogo");

        using (var missingReason = await PlatformJourney.PostAsync(client, Categories, new { name = "Sin motivo" }, Ct))
        {
            var problem = await examples.RecordAsync("Alta sin motivo", "POST", Categories, missingReason, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
            Assert.Equal("Forms.Template.ReasonRequired", problem.GetProperty("code").GetString());
        }

        using (var wrongPosition = await PlatformJourney.PostAsync(client, $"{Categories}/{first.Id}/move",
            new { direction = "Up", first.Version, reason = "Reordenar" }, Ct))
        {
            var problem = await examples.RecordAsync("Mover desde un extremo", "POST", Category + "/move", wrongPosition, Ct);
            Assert.Equal(HttpStatusCode.Conflict, wrongPosition.StatusCode);
            Assert.Equal("Forms.TemplateCategory.MoveOutOfRange", problem.GetProperty("code").GetString());
        }

        using (var moved = await PlatformJourney.PostAsync(client, $"{Categories}/{second.Id}/move",
            new { direction = "Up", second.Version, reason = "Priorizar mantenimiento" }, Ct))
        {
            var data = await examples.RecordAsync("Subir categoría", "POST", Category + "/move", moved, Ct);
            Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
            second = second with { Version = data.GetProperty("version").GetUInt32() };
        }

        using (var old = await client.PutAsJsonAsync($"{Categories}/{first.Id}",
            new { name = "Logística terrestre", first.Version, reason = "Nombre actualizado" }, Ct))
        {
            await examples.RecordAsync("Cambiar categoría con versión anterior", "PUT", Category, old, Ct);
            Assert.Equal(HttpStatusCode.Conflict, old.StatusCode);
        }

        using (var renamed = await client.PutAsJsonAsync($"{Categories}/{second.Id}",
            new { name = "Mantenimiento preventivo", second.Version, reason = "Detallar categoría" }, Ct))
        {
            var data = await examples.RecordAsync("Cambiar categoría", "PUT", Category, renamed, Ct);
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
            second = second with { Version = data.GetProperty("version").GetUInt32() };
        }

        using (var listed = await client.GetAsync(Categories, Ct))
        {
            var data = await examples.RecordAsync("Listar categorías", "GET", Categories, listed, Ct);
            Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
            var items = data.GetProperty("items");
            Assert.Equal(second.Id, items[0].GetProperty("id").GetGuid());
            Assert.Equal(first.Id, items[1].GetProperty("id").GetGuid());
            first = first with { Version = items[1].GetProperty("version").GetUInt32() };
        }

        using var delete = new HttpRequestMessage(HttpMethod.Delete, $"{Categories}/{second.Id}")
        {
            Content = JsonContent.Create(new { second.Version, reason = "Quitar categoría sin uso" }),
        };
        using var deleted = await client.SendAsync(delete, Ct);
        await examples.RecordAsync("Borrar categoría sin plantillas", "DELETE", Category, deleted, Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await RecordTemplatesAsync(client, examples, first);
        await RecordCategoryErrorsAsync(client, examples, first.Id, initialVersion);
        await using var scope = host.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
            .Where(item => item.ActorId == account.UserId && item.Type == SecurityEventType.PlatformSettingsChanged).ToListAsync(Ct);
        Assert.Contains(stored, item => item is { TargetTenantId: null, Reason: "Priorizar mantenimiento" });
        Assert.Contains(stored, item => item is { TargetTenantId: null, Reason: "Plantilla creada" });
        Assert.Contains(stored, item => item is { TargetTenantId: null, Reason: "Borrador guardado" });
        Assert.Contains(stored, item => item is { TargetTenantId: null, Reason: "Publicar visita" });
        Assert.DoesNotContain(stored, item => item.Reason == "Nombre actualizado");
        // Cada evento dice qué plantilla o qué categoría cambió.
        Assert.All(stored, item => Assert.True(item.Changes!.Contains("\"forms.template\"", StringComparison.Ordinal)
            || item.Changes.Contains("\"forms.templateCategory\"", StringComparison.Ordinal), item.Changes));
    }

    [Fact]
    public async Task An_operator_without_the_templates_permission_is_forbidden()
    {
        using var client = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Tenants.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        using var list = await client.GetAsync(Templates, Ct);
        using var categories = await client.GetAsync(Categories, Ct);
        using var created = await PlatformJourney.PostAsync(client, Templates, new { name = "Sin permiso", categoryId = Guid.NewGuid() }, Ct);
        using var draft = await client.PutAsJsonAsync($"{Templates}/{Guid.NewGuid()}/draft", new { categoryId = Guid.NewGuid(), version = 1 }, Ct);

        Assert.All([list, categories, created, draft], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    private static async Task<PlatformFormTemplateCategoryResponse> CreateCategoryAsync(HttpClient client,
        ContractExampleRecorder examples, string name, string reason)
    {
        using var response = await PlatformJourney.PostAsync(client, Categories, new { name, reason }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = await examples.RecordAsync("Alta de categoría " + name, "POST", Categories, response, Ct);
        return data.Deserialize<PlatformFormTemplateCategoryResponse>(Json)!;
    }
}
