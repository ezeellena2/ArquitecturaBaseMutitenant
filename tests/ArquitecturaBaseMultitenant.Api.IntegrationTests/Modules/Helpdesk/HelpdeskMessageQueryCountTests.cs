using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Mide la lectura del hilo privado con mensajes del autor, respuestas de Soporte y una página siguiente.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskMessageQueryCountTests(ApiFactory factory)
{
    private const string Route = "GET /api/organization/helpdesk/requests/{id}/messages";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute(Route)]
    public async Task Messages_load_ten_or_one_hundred_rows_with_the_same_query_count()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        var recorder = new RequestSqlRecorder();
        using var host = recorder.Attach(installed);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Conversación");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct);
        var period = member!.PeriodId!.Value;
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        var messages = services.GetRequiredService<IHelpdeskMessageRepository>();
        var start = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-1);
        var request = HelpdeskRequest.Create(owner.UserId, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Detalle de prueba", "Descripción del problema", HelpdeskVisibility.Private, start).Value;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            requests.Add(request, HelpdeskParticipant.ForAuthor(request));
            // En ambos tamaños queda una respuesta pendiente de lectura para calcular el corte del comprobante.
            for (var i = 1; i <= ConstantQueryCount.Rows * 10 + 1; i++)
            {
                var atUtc = start.AddSeconds(i);
                if (i % 2 == 0)
                {
                    messages.Add(HelpdeskMessage.Reply(request, owner.UserId, period, $"Consulta {i}", atUtc).Value);
                    continue;
                }
                var fact = request.RecordFact(HelpdeskFactKind.Reply, $"comment:{i}", atUtc);
                messages.AddFact(fact);
                messages.Add(HelpdeskMessage.Publish(fact, FormattableString.Invariant($"{i}"), $"Respuesta {i}", atUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);

        var path = $"/api/organization/helpdesk/requests/{request.Id}/messages";
        await ConstantQueryCount.AssertAsync(recorder, Route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }
}
