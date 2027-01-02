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
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task Lists_follow_the_chosen_order_across_pages_even_if_the_last_row_changes()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Orden");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = (await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct))!;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        HelpdeskRequest Row(string title, int hoursAgo, HelpdeskRequestType type, string? number, HelpdeskRequestStatus status)
        {
            var row = HelpdeskRequest.Create(owner.UserId, member.PeriodId!.Value, HelpdeskRequestOrigin.Web,
                type, title, "Detalle", HelpdeskVisibility.Shared, now.AddHours(-hoursAgo)).Value;
            if (number is null) return row;
            Assert.True(row.LinkTicket(title, number, now));
            if (status != HelpdeskRequestStatus.Received) Assert.True(row.ApplyStatus(status, now));
            return row;
        }

        HelpdeskRequest[] rows =
        [
            Row("Ábaco", 1, HelpdeskRequestType.Improvement, "SOP-10", HelpdeskRequestStatus.Resolved),
            Row("Zócalo", 2, HelpdeskRequestType.Problem, "SOP-9", HelpdeskRequestStatus.InProgress),
            Row("banco", 3, HelpdeskRequestType.Problem, null, HelpdeskRequestStatus.Received),
            Row("Cable", 4, HelpdeskRequestType.Improvement, "SOP-100", HelpdeskRequestStatus.Received),
            Row("Banco", 5, HelpdeskRequestType.Problem, null, HelpdeskRequestStatus.Received),
        ];
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in rows) requests.Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        foreach (var route in new[] { Base + "requests", Base + "own-requests" })
        {
            await AssertOrderAsync(client, route, "", 0, 1, 2, 3, 4);
            await AssertOrderAsync(client, route, "-createdAt", 0, 1, 2, 3, 4);
            await AssertOrderAsync(client, route, "createdAt", 4, 3, 2, 1, 0);
            await AssertOrderAsync(client, route, "title", 0, 2, 4, 3, 1);
            await AssertOrderAsync(client, route, "type", 1, 2, 4, 0, 3);
            await AssertOrderAsync(client, route, "status", 2, 3, 4, 1, 0);
            await AssertOrderAsync(client, route, "-status", 0, 1, 2, 3, 4);
            // Sin número van al final en los dos sentidos.
            await AssertOrderAsync(client, route, "number", 1, 0, 3, 2, 4);
            await AssertOrderAsync(client, route, "-number", 3, 0, 1, 2, 4);
            foreach (var invalid in new[] { "description", "--title", "requestedBy" })
            {
                using var response = await client.GetAsync(route + "?sort=" + invalid, Ct);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        // La última fila de la tanda deja de cumplir el filtro antes de pedir la siguiente.
        const string open = Base + "own-requests?status=Open&sort=title&limit=3";
        var first = await client.GetFromJsonAsync<JsonElement>(open, Ct);
        Assert.Equal([rows[2].Id, rows[4].Id, rows[3].Id], Ids(first));
        var db = services.GetRequiredService<ApplicationDbContext>();
        var incident = HelpdeskIncidentSummary.From(Guid.CreateVersion7(), "SYS-PRUEBA", now.AddHours(-3), HelpdeskRequestStatus.Received);
        Assert.True((await unit.ExecuteInTransactionAsync(async token =>
        {
            var last = await db.Set<HelpdeskRequest>().SingleAsync(row => row.Id == rows[3].Id, token);
            Assert.True(last.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
            db.Add(incident);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var next = await client.GetFromJsonAsync<JsonElement>(open + "&after=" + first.GetProperty("nextCursor").GetString(), Ct);
        Assert.Equal([rows[1].Id], Ids(next));

        // Las fallas de Sistema se ordenan junto con los pedidos, sin repetir ni saltear.
        foreach (var sort in new[] { "title", "-type", "status", "-number", "createdAt" })
        {
            var seen = new List<Guid>();
            for (string? after = ""; after is not null;)
            {
                var page = await client.GetFromJsonAsync<JsonElement>($"{Base}requests?limit=2&sort={sort}" + (after.Length == 0 ? "" : "&after=" + after), Ct);
                seen.AddRange(Ids(page));
                after = page.GetProperty("hasMore").GetBoolean() ? page.GetProperty("nextCursor").GetString() : null;
            }

            Assert.Equal(rows.Select(row => row.Id).Append(incident.Id).Order(), seen.Order());
        }

        async Task AssertOrderAsync(HttpClient http, string route, string sort, params int[] expected)
        {
            var found = new List<Guid>();
            string? after = null;
            do
            {
                var page = await http.GetFromJsonAsync<JsonElement>(
                    route + "?limit=2" + (sort.Length == 0 ? "" : "&sort=" + sort) + (after is null ? "" : "&after=" + after), Ct);
                Assert.Equal(rows.Length, page.GetProperty("totalCount").GetInt32());
                found.AddRange(Ids(page));
                after = page.GetProperty("hasMore").GetBoolean() ? page.GetProperty("nextCursor").GetString() : null;
            } while (after is not null);
            Assert.Equal(expected.Select(index => rows[index].Title + rows[index].JiraKey),
                found.Select(id => rows.Single(row => row.Id == id)).Select(row => row.Title + row.JiraKey));
        }
    }

    private static Guid[] Ids(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];

    private static async Task AssertFoundAsync(HttpClient client, string path, params Guid[] expected)
    {
        var page = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(expected.Order(), page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Order());
        Assert.Equal(expected.Length, page.GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain("zafiro", page.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
