using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Consultas constantes de las rutas de plantillas y categorías, de la organización y de Plataforma (KAN-723). Las plantillas son
/// de toda la instalación y sus versiones no se pueden borrar: la clase usa su propia base, así no las ven las demás pruebas.
/// </summary>
public sealed class FormTemplateQueryCountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int Volume = FormQueryCountStage.Volume;
    private const string Library = FormsTestData.Forms + "/templates";
    private const string LibraryCategories = FormsTestData.Forms + "/template-categories";
    private const string Templates = "/api/platform/forms/templates";
    private const string Categories = "/api/platform/forms/template-categories";

    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/templates")]
    [ConstantQueryRoute("GET /api/organization/forms/template-categories")]
    [ConstantQueryRoute("GET /api/platform/forms/templates")]
    [ConstantQueryRoute("GET /api/platform/forms/template-categories")]
    [ConstantQueryRoute("GET /api/platform/forms/templates/{id}/versions")]
    public async Task Template_routes_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas de plantillas");
        // Cada versión la publicó otra cuenta, así nombrar a quien publicó se nota si va de a una.
        var publishers = await stage.AccountsAsync(Volume, "Operación", ct);
        var (templateIds, historyId) = await SeedTemplatesAsync(stage, publishers, ct);
        await SeedCopiesAsync(stage, templateIds, ct);

        using var platform = stage.Host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(stage.Host, platform, ct);
        await PlatformOperators.GrantAsync(stage.Host.Services, account.UserId, [PlatformPermissions.Forms.ManageTemplates], ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", ct);

        await stage.AssertGetAsync("GET /api/organization/forms/templates", Library, ct);
        await stage.AssertGetAsync("GET /api/organization/forms/template-categories", LibraryCategories, ct);
        await ConstantQueryCount.AssertAsync(stage.Recorder, "GET /api/platform/forms/templates",
            size => ConstantQueryCount.GetPageAsync(platform, Templates, size, ct));
        await ConstantQueryCount.AssertAsync(stage.Recorder, "GET /api/platform/forms/template-categories",
            size => ConstantQueryCount.GetPageAsync(platform, Categories, size, ct));
        await ConstantQueryCount.AssertAsync(stage.Recorder, "GET /api/platform/forms/templates/{id}/versions",
            size => ConstantQueryCount.GetPageAsync(platform, $"{Templates}/{historyId:D}/versions", size, ct, "limit"));
    }

    // Una categoría con su plantilla publicada por fila y, aparte, una plantilla con una versión por fila.
    private static async Task<(Guid[] TemplateIds, Guid HistoryId)> SeedTemplatesAsync(FormQueryCountStage stage,
        Guid[] publishers, CancellationToken ct)
    {
        await using var scope = stage.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var at = FormQueryCountStage.StartUtc;
        var position = await db.Set<FormTemplateCategory>().MaxAsync(category => (int?)category.Position, ct) ?? 0;
        var entities = new List<object>();
        var templateIds = new Guid[Volume];
        var categoryId = Guid.Empty;
        for (var index = 0; index < Volume; index++)
        {
            var category = FormTemplateCategory.Create($"Rubro {index:D3}", position + index + 1).Value;
            var template = FormTemplate.Create($"Plantilla {index:D3}", category.Id).Value;
            Assert.True(template.SaveDraft(Package($"Plantilla {index:D3}"), category.Id, null, at).IsSuccess);
            var version = template.Publish(null, "Publicación", publishers[index], at).Value.VersionToAdd!;
            entities.AddRange([category, template, version]);
            templateIds[index] = template.Id;
            categoryId = category.Id;
        }

        var history = FormTemplate.Create("Con historia", categoryId).Value;
        FormTemplateVersion? current = null;
        for (var index = 0; index < Volume; index++)
        {
            var publishedAt = at.AddMinutes(index);
            Assert.True(history.SaveDraft(Package($"Con historia {index:D3}"), categoryId, current, publishedAt).IsSuccess);
            current = history.Publish(current, "Publicación", publishers[index], publishedAt).Value.VersionToAdd!;
            entities.Add(current);
        }

        entities.Add(history);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(entities);
            db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Preparar plantillas de prueba", at));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return (templateIds, history.Id);
    }

    // Dos formularios de la organización hechos con cada plantilla, así la biblioteca tiene usos que resolver en cada fila.
    private static Task SeedCopiesAsync(FormQueryCountStage stage, Guid[] templateIds, CancellationToken ct) =>
        stage.SaveAsync((db, _, _) =>
        {
            for (var index = 0; index < templateIds.Length * 2; index++)
                db.Add(FormDefinition.CreateFromTemplate($"Copia {index:D3}", $"T{index:D3}", FormDraft.Empty(),
                    templateIds[index / 2], 1).Value);
            return Task.CompletedTask;
        }, ct);

    private static FormTemplatePackage Package(string name) => new FormTemplateDraft(name, "Relevamiento de prueba", "VIS", "Enviar",
        FormAudience.Employees, [new(Guid.CreateVersion7(), FormQuestionType.ShortText, "Hallazgo", false)], [], [], []).ToPackage();
}
