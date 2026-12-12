using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Anular una respuesta por el asistente (93): la respuesta de un formulario dado de baja también se anula, así que la lista de
/// formularios lo ofrece, después de los activos, como ya lo acepta al resolverlo por nombre.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecordActionSourceTests(ApiFactory factory)
{
    private const string Action = "formrecords.void@1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deactivated_form_is_offered_after_the_active_ones_to_void_its_responses()
    {
        var scenario = await new FormRecordActionScenarios().PrepareAsync(factory, Action, Ct);
        using var owner = scenario.Client;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(scenario.TenantId);
            var deactivated = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var formId = await db.Set<FormDefinition>().Where(row => row.Name == "Visita del taller").Select(row => row.Id).SingleAsync(ct);
                var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == formId, ct);
                return state.Deactivate(scenario.Requester.UserId, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(deactivated.IsSuccess);
        }
        var actor = await AssistantExecutionActorTests.CaptureAsync(owner);

        var first = Value(await ListAsync(actor, null, 1));
        Assert.DoesNotContain(first.Items, row => row.Name == "Visita del taller");
        Assert.Contains(first.Items, row => row.Name == "Visita del depósito");
        Assert.True(first.HasNext);
        var second = Value(await ListAsync(actor, null, 2));
        Assert.Equal(["Visita del taller"], second.Items.Select(row => row.Name));
        Assert.False(second.HasNext);
        // Si la búsqueda solo encuentra dados de baja, aparecen en la primera página.
        Assert.Equal(["Visita del taller"], Value(await ListAsync(actor, "taller", 1)).Items.Select(row => row.Name));
    }

    private static PagedResult<AssistantActionChoiceRow> Value(Result<PagedResult<AssistantActionChoiceRow>> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListAsync(ExecutionActor actor, string? search, int page)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
        try
        {
            using var scope = factory.Services.CreateScope();
            var services = scope.ServiceProvider;
            var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
            Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
            using (services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value))
                return await services.GetRequiredService<ICapabilityReadOnlyScope>()
                    .RunAsync<IEnumerable<IAssistantActionSource>, Result<PagedResult<AssistantActionChoiceRow>>>((sources, ct) =>
                    {
                        var source = sources.Single(item => item.Definitions.Any(definition => definition.Key == Action));
                        var definition = source.Definitions.Single(item => item.Key == Action);
                        return source.ListChoicesAsync(new AssistantActionChoiceRequest(definition, "formId", search, page, null), ct);
                    }, Ct);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
