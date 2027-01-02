using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Paridad con ArquitecturaBase: la lista busca en la descripción y admite varios estados, sin revelar lo privado por un canal.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskRequestSearchTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk/";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_search_the_description_and_combine_states_without_revealing_private_text()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Búsqueda");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = (await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct))!;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        HelpdeskRequest Row(string title, string description, HelpdeskVisibility visibility, HelpdeskRequestStatus status)
        {
            var row = HelpdeskRequest.Create(owner.UserId, member.PeriodId!.Value, HelpdeskRequestOrigin.Web,
                HelpdeskRequestType.Problem, title, description, visibility, now.AddHours(-1)).Value;
            if (status == HelpdeskRequestStatus.Received) return row;
            Assert.True(row.LinkTicket(title, "SOP-" + title, now));
            Assert.True(row.ApplyStatus(status, now));
            return row;
        }

        var received = Row("Planilla", "Aparece el cartel Zafiro al guardar", HelpdeskVisibility.Shared, HelpdeskRequestStatus.Received);
        var working = Row("Informe", "Sin novedades", HelpdeskVisibility.Shared, HelpdeskRequestStatus.InProgress);
        var resolved = Row("Recibo", "También decía zafiro", HelpdeskVisibility.Private, HelpdeskRequestStatus.Resolved);
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in new[] { received, working, resolved }) requests.Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        foreach (var route in new[] { Base + "requests", Base + "own-requests" })
        {
            await AssertFoundAsync(client, route + "?search=ZAFIRO", received.Id, resolved.Id);
            await AssertFoundAsync(client, route + "?statuses=Received&statuses=Resolved", received.Id, resolved.Id);
            await AssertFoundAsync(client, route + "?statuses=InProgress&statuses=Resolved&search=zafiro", resolved.Id);
            await AssertFoundAsync(client, route + "?status=Open", received.Id, working.Id);
            foreach (var invalid in new[] { "?status=Open&statuses=Resolved", "?statuses=NoExiste", "?statuses=9" })
            {
                using var response = await client.GetAsync(route + invalid, Ct);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        // Por un canal, quien tiene lectura total ve que hay un pedido privado y no puede ubicarlo por lo que dice.
        var reader = services.GetRequiredService<IHelpdeskRequestReader>();
        var other = new HelpdeskReadAccess(tenant, new(tenant, Guid.NewGuid(), Guid.NewGuid(), true, true), null, true);
        var found = await reader.ListAsync(new("zafiro", null, null, null, null, null, null), other, false, "Pedido privado", Ct);
        Assert.Equal(received.Id, Assert.Single(found.Page.Items).Item.Id);
        var hidden = await reader.ListAsync(new("Pedido privado", null, null, null, null, null, null), other, false, "Pedido privado", Ct);
        Assert.Equal(resolved.Id, Assert.Single(hidden.Page.Items).Item.Id);
    }

    private static async Task AssertFoundAsync(HttpClient client, string path, params Guid[] expected)
    {
        var page = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(expected.Order(), page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Order());
        Assert.Equal(expected.Length, page.GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain("zafiro", page.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
