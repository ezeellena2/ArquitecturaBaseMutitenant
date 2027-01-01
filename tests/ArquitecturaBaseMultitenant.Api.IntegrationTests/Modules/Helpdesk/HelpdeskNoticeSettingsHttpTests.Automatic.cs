using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>S2b. Desde los avisos de Jira hasta el transporte, sin pedir una actualización ni vaciar el outbox a mano.</summary>
public sealed partial class HelpdeskNoticeSettingsHttpTests
{
    [Fact]
    public async Task Two_copies_process_repeated_jira_events_and_send_only_eligible_notices_automatically()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var probe = new PhoneProbe();
        var jira = new NoticeJira(probe);
        await using var one = jira.Start(database);
        await using var two = jira.Start(database);
        using var client = Client(one);
        using var first = Client(one);
        using var second = Client(two);
        var author = await AccountJourney.RegisterAsync(one, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(one, client, author, "Entrega automática");
        await using var scope = HelpdeskPermissionChange.Open(one.Services, tenant);
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var reopening = await AddAsync("Solo reapertura");
        var revoked = await AddAsync("Retira su elección");
        var missing = await AddAsync("Sin plantilla");
        var outsider = await AddAsync("Sin participación");
        var linked = await SubmitSharedAsync(client, db);
        var request = await PrepareDeliveryAsync(services, probe, author.UserId, [reopening, revoked, missing], outsider, linked: linked);
        await ChooseAsync(services, author.UserId, true, true, true, Ct);
        await ChooseAsync(services, reopening, false, false, true, Ct);
        await ChooseAsync(services, missing, true, false, false, Ct);
        var target = new HelpdeskTicketTarget(tenant, request);
        var clock = services.GetRequiredService<TimeProvider>();
        var start = clock.GetUtcNow().UtcDateTime;
        var reads = 0;
        var closed = false;
        probe.Route = async (route, token) =>
        {
            if (route.UserId == revoked && Interlocked.Increment(ref reads) == 2)
            {
                // La primera autorización ya pasó. Otra copia cambia la preferencia antes del último control.
                await using var other = HelpdeskPermissionChange.Open(two.Services, tenant);
                await ChooseAsync(other.ServiceProvider, revoked, false, false, false, token);
            }
            return route.UserId == missing || closed
                ? route with { LastInboundAtUtc = start.AddDays(-1), TemplateAvailable = route.UserId != missing }
                : route;
        };

        await jira.PublishAsync(target, HelpdeskFactKind.Reply, start, first, second);
        await SettledAsync(db, tenant, 3);
        var text = Assert.Single(probe.Sent);
        Assert.Equal(probe.Methods[author.UserId].Value, text.Phone);
        Assert.Equal($"https://app.example.test/org/soporte/{request:D}", text.Link);
        Assert.Empty(text.Template);
        Assert.Equal(2, reads);
        closed = true;
        await jira.PublishAsync(target, HelpdeskFactKind.Resolution, clock.GetUtcNow().UtcDateTime, first, second);
        await SettledAsync(db, tenant, 4);
        Assert.Equal(2, probe.Sent.Count);
        await jira.PublishAsync(target, HelpdeskFactKind.Reopening, clock.GetUtcNow().UtcDateTime, first, second);
        await SettledAsync(db, tenant, 6);
        await VerifyAutomaticDeliveriesAsync(db, request, probe, author.UserId, reopening, revoked, missing);

        async Task<Guid> AddAsync(string name)
        {
            var member = await OrganizationJourney.AddNamedMemberAsync(database, tenant, name, Ct);
            return (await services.GetRequiredService<IMemberReader>().FindUserIdAsync(member, Ct))!.Value;
        }
    }

    private static async Task<HelpdeskRequest> SubmitSharedAsync(HttpClient client, ApplicationDbContext db)
    {
        using var post = new HttpRequestMessage(HttpMethod.Post, Base + "requests");
        post.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        post.Content = new MultipartFormDataContent
        {
            { new StringContent("Problem"), "type" },
            { new StringContent("Shared"), "visibility" },
            { new StringContent("Pedido compartido"), "title" },
            { new StringContent("Falla de prueba"), "description" },
        };
        using var response = await client.SendAsync(post, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        while (true)
        {
            var ticket = await db.Set<HelpdeskTicket>().AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, stop.Token);
            if (ticket is { Status: HelpdeskRequestStatus.InProgress, JiraId: "98031" })
                return await db.Set<HelpdeskRequest>().AsNoTracking().SingleAsync(r => r.Id == id, stop.Token);
            await Task.Delay(100, stop.Token);
        }
    }

    private static async Task ChooseAsync(IServiceProvider services, Guid user, bool reply, bool resolution, bool reopening, CancellationToken ct)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var preference = await db.Set<HelpdeskNoticePreference>().SingleAsync(p => p.UserId == user, token);
            preference.Change(reply, resolution, reopening);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(result.IsSuccess);
    }

    private static async Task SettledAsync(ApplicationDbContext db, Guid tenant, int expected)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        while (true)
        {
            var states = await db.OutboxMessages.AsNoTracking().Where(row => row.TenantId == tenant &&
                row.Channel == IHelpdeskNoticeDeliveryRepository.Channel).Select(row => row.Status).ToListAsync(stop.Token);
            Assert.True(states.Count <= expected);
            if (states.Count == expected && !states.Contains(OutboxStatus.Pending)) return;
            await Task.Delay(100, stop.Token);
        }
    }

    private static async Task VerifyAutomaticDeliveriesAsync(ApplicationDbContext db, Guid request, PhoneProbe probe,
        Guid author, Guid reopening, Guid revoked, Guid missing)
    {
        var deliveries = await (from delivery in db.Set<HelpdeskNoticeDelivery>().AsNoTracking()
                                join fact in db.Set<HelpdeskFact>() on delivery.FactId equals fact.Id
                                join message in db.OutboxMessages on delivery.MessageId equals message.Id
                                where delivery.RequestId == request
                                select new { delivery.UserId, delivery.MessageId, fact.Kind, fact.Episode, message.Status, message.LastErrorCode })
            .ToListAsync(Ct);
        Assert.Equal(6, deliveries.Count);
        var sent = deliveries.Where(d => d.Status == OutboxStatus.Sent).ToArray();
        Assert.Equal(4, sent.Length);
        Assert.Equal(sent.Select(r => r.MessageId).Order(), probe.Sent.Select(r => r.Id).Order());
        var byKind = sent.Where(r => r.UserId == author).ToDictionary(r => r.Kind);
        Assert.Equal(byKind[HelpdeskFactKind.Reply].Episode, byKind[HelpdeskFactKind.Resolution].Episode);
        Assert.NotEqual(byKind[HelpdeskFactKind.Reply].Episode, byKind[HelpdeskFactKind.Reopening].Episode);
        Assert.Equal(HelpdeskFactKind.Reopening, Assert.Single(sent, d => d.UserId == reopening).Kind);
        foreach (var delivery in sent.Where(r => r.Kind != HelpdeskFactKind.Reply))
        {
            var receipt = Assert.Single(probe.Sent, r => r.Id == delivery.MessageId);
            Assert.Equal(probe.Methods[delivery.UserId].Value, receipt.Phone);
            Assert.Equal("soporte_novedad", receipt.Template);
            Assert.Null(receipt.Link);
        }
        Assert.Equal("ServiceNotice.Revoked", Assert.Single(deliveries, d => d.UserId == revoked).LastErrorCode);
        Assert.Equal("ServiceNotice.Template", Assert.Single(deliveries, d => d.UserId == missing).LastErrorCode);
    }
}
