using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La bandeja se consulta con el permiso de lectura propio de Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskInboxTests(ApiFactory factory)
{
    private const string Path = "/api/platform/helpdesk/requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PlatformPermissions.Settings.Manage, HttpStatusCode.Forbidden)]
    [InlineData(PlatformPermissions.Helpdesk.Read, HttpStatusCode.OK)]
    public async Task Inbox_requires_individual_platform_permission(string permission, HttpStatusCode expected)
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [permission], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        using var page = await client.GetAsync(Path, Ct);
        Assert.Equal(expected, page.StatusCode);
    }

    [Fact]
    [ConstantQueryRoute("GET /api/platform/helpdesk/requests")]
    public async Task Inbox_keeps_the_whole_history_searchable_without_per_row_queries()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        var recorder = new RequestSqlRecorder();
        using var host = recorder.Attach(installed);
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var user = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, user, "Historial");
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await AuthorizeAsync(host.Services, host, client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user.UserId, Ct);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-3);
        var rows = Enumerable.Range(0, 1001).Select(i => HelpdeskRequest.Create(user.UserId, member!.PeriodId!.Value,
            HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, i == 1000 ? "Consulta antigua" : $"Trámite {i}",
            "Contenido privado", HelpdeskVisibility.Private, now.AddSeconds(-(i / 80))).Value).ToArray();
        var unit = services.GetRequiredService<IUnitOfWork>();
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        var inbox = services.GetRequiredService<IHelpdeskInboxRepository>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in rows) requests.Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in rows) inbox.Add(HelpdeskTicket.From(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var path = $"{Path}?organizationId={tenant}";
        await ConstantQueryCount.AssertAsync(recorder, "GET " + Path, async size =>
        {
            var page = await PageAsync($"{path}&limit={size}");
            Assert.Equal(size, page.GetProperty("items").GetArrayLength());
            Assert.True(page.GetProperty("totalCapped").GetBoolean());
        });
        var exact = await PageAsync(path + "&search=tramite");
        Assert.Equal(1000, exact.GetProperty("totalCount").GetInt32());
        Assert.False(exact.GetProperty("totalCapped").GetBoolean());
        var old = await PageAsync(path + "&search=antigua");
        Assert.Equal(rows[^1].Id, Assert.Single(old.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var detail = await client.GetAsync($"{Path}/{rows[^1].Id}", Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        foreach (var sort in new[] { "-receivedAt", "title", "-type", "code", "status", "receivedAt" })
        {
            var visited = new HashSet<Guid>();
            string? after = null;
            do
            {
                var page = await PageAsync($"{path}&sort={sort}&limit=100" + (after is null ? "" : "&after=" + after));
                foreach (var item in page.GetProperty("items").EnumerateArray())
                    Assert.True(visited.Add(item.GetProperty("id").GetGuid()), sort);
                after = page.GetProperty("hasMore").GetBoolean() ? page.GetProperty("nextCursor").GetString() : null;
            } while (after is not null);
            Assert.True(visited.SetEquals(rows.Select(row => row.Id)), sort);
        }

        async Task<JsonElement> PageAsync(string url)
        {
            using var page = await client.GetAsync(url, Ct);
            Assert.True(page.IsSuccessStatusCode, $"{url} {page.StatusCode}");
            var body = await page.Content.ReadFromJsonAsync<JsonElement>(Ct);
            return body.GetProperty("requests");
        }
    }

    [Fact]
    public async Task Private_request_and_two_captures_each_record_the_exact_scope_once()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Lectura");
        using var picture = new SKBitmap(21, 23);
        picture.Erase(SKColors.Blue);
        using var second = picture.Encode(SKEncodedImageFormat.Png, 100);
        const string title = "Consulta de prueba reservada";
        using var submitted = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"),
            title, ContractExamplePhoto.Create(), second.ToArray());
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var id = (await submitted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await using (var source = host.Services.CreateAsyncScope())
        {
            source.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var publisher = source.ServiceProvider.GetRequiredService<IHelpdeskInboxService>();
            Assert.True((await publisher.PublishAsync(id, Ct)).IsSuccess);
            Assert.True((await publisher.PublishAsync(id, Ct)).IsSuccess);
        }
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var actor = await AuthorizeAsync(host.Services, host, client);
        using var detail = await client.GetAsync($"{Path}/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var files = (await detail.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("captures");
        Assert.Equal(2, files.GetArrayLength());
        foreach (var file in files.EnumerateArray())
        {
            var fileId = file.GetProperty("fileId").GetGuid();
            using var image = await client.GetAsync($"{Path}/{id}/captures/{fileId}", Ct);
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.True(image.Headers.CacheControl?.NoStore);
        }
        await using var audit = host.Services.CreateAsyncScope();
        var changes = await audit.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<SecurityEvent>()
            .Where(x => x.ActorId == actor && x.TargetTenantId == tenant).Select(x => x.Changes).ToArrayAsync(Ct);
        Assert.Equal(3, changes.Length);
        Assert.Equal(2, changes.Count(x => x.Contains("helpdeskCapture", StringComparison.Ordinal)));
        Assert.All(changes, json =>
        {
            Assert.Contains(id.ToString(), json, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("helpdeskPrivate", json);
            Assert.DoesNotContain(title, json);
        });
    }

    private static async Task<Guid> AuthorizeAsync(IServiceProvider services,
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, HttpClient client)
    {
        var op = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(services, op.UserId, [PlatformPermissions.Helpdesk.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return op.UserId;
    }
}
