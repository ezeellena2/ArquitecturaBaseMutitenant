using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · B2: el único filtro de disponibilidad. <see cref="FormAvailabilityPolicy"/> en memoria y
/// <see cref="FormAvailabilityQueryFilters"/> en SQL dicen lo mismo, y el envío desde el chat no ofrece ni encuentra un formulario
/// dado de baja ni uno borrado; el de otra organización tampoco aparece.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormLifecycleTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_policy_and_the_sql_filter_agree_and_neither_a_deactivated_nor_a_deleted_form_is_offered_or_found()
    {
        var (_, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Disponibilidad");
        var (active, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Activo", "ACT", 0, StartUtc);
        var (deactivated, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Dado de baja", "BAJ", 0, StartUtc);
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BOR", 0, StartUtc);
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");
        await DeactivateAsync(tenantId, deactivated, ownerId);
        await DeleteAsync(tenantId, deleted);

        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Disponibilidad ajena");
        await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AJE", 0, StartUtc);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();

        // Las filas de estado de lo que la organización puede leer (lo borrado no llega) decididas en memoria, contra el filtro en SQL.
        var states = await (from form in db.Set<FormDefinition>().AsNoTracking()
                            join state in db.Set<FormDefinitionState>().AsNoTracking() on form.Id equals state.DefinitionId
                            select state).ToListAsync(Ct);
        Assert.Equal(new[] { active, deactivated, draft }.Order(), states.Select(state => state.DefinitionId).Order());
        var inMemory = states.Where(FormAvailabilityPolicy.IsAvailable).Select(state => state.DefinitionId).Order().ToArray();
        var inSql = (await FormAvailabilityQueryFilters.Available(db, tenantId).Select(row => row.Form.Id).ToListAsync(Ct))
            .Order().ToArray();
        Assert.Equal(inMemory, inSql);
        Assert.Equal([active], inSql);
        await AssertOnlyTheActiveIsSendableAsync(tenantId, active, [deactivated, deleted]);
    }

    // El envío desde el chat, con la organización como la deja el canal: la lista y la búsqueda por id solo ven el activo.
    private async Task AssertOnlyTheActiveIsSendableAsync(Guid tenantId, Guid active, Guid[] hiddenForms)
    {
        var hiddenVersions = new Dictionary<Guid, Guid>();
        foreach (var hidden in hiddenForms) hiddenVersions[hidden] = await ActiveVersionIdAsync(tenantId, hidden);

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
        var recipient = StructuredRecipient.Contact(Guid.NewGuid());
        var offered = await source.ListSendableAsync(recipient, new ListFormsRequest(), Ct);
        Assert.Equal([active], offered.Items.Select(choice => choice.DefinitionId));
        Assert.Equal(1, offered.TotalCount);
        Assert.Equal([active], (await source.ListSendableAsync(recipient, new ListFormsRequest { Search = "ACTIVO" }, Ct)).Items
            .Select(choice => choice.DefinitionId));
        Assert.Empty((await source.ListSendableAsync(recipient, new ListFormsRequest { Search = "baja" }, Ct)).Items);

        var activeVersion = Assert.Single(offered.Items).VersionId;
        Assert.NotNull(await source.FindSendableAsync(recipient, active, activeVersion, Ct));
        foreach (var (hidden, versionId) in hiddenVersions)
        {
            Assert.Null(await source.FindSendableAsync(recipient, hidden, versionId, Ct));
        }
    }

    private async Task<Guid> SeedDraftAsync(Guid tenantId, string name, string prefix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Nombre", Help: null, Required: false, 80, null, null, null,
                CatalogId: null, Presentation: null, [])], []).Value;
        await SaveAsync(services, db =>
        {
            db.AddRange(definition, FormDefinitionState.Create(definition.Id));
            return Task.CompletedTask;
        });
        return definition.Id;
    }

    private async Task DeactivateAsync(Guid tenantId, Guid formId, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db =>
        {
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == formId, Ct);
            Assert.True(state.Deactivate(userId, StartUtc.AddHours(1)).IsSuccess);
        });
    }

    // Borrar es lógico: el interceptor convierte el Remove en IsDeleted, y el filtro SoftDelete lo saca de las lecturas.
    private async Task DeleteAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db => db.Remove(await db.Set<FormDefinition>().SingleAsync(row => row.Id == formId, Ct)));
    }

    private async Task<Guid> ActiveVersionIdAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return (await services.GetRequiredService<ApplicationDbContext>().Set<FormDefinitionState>().AsNoTracking()
            .SingleAsync(row => row.DefinitionId == formId, Ct)).ActiveVersionId!.Value;
    }

    private static async Task SaveAsync(IServiceProvider services, Func<ApplicationDbContext, Task> work)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await work(db);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
