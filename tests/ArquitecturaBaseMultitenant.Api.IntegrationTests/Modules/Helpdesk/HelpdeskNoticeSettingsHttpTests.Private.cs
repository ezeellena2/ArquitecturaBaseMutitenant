using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>S2b. Poder leer todos los pedidos no convierte a otra persona en destinataria del aviso privado.</summary>
public sealed partial class HelpdeskNoticeSettingsHttpTests
{
    [Fact]
    public async Task Only_the_author_receives_the_private_resolution_even_when_a_read_all_member_opted_in()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var probe = new PhoneProbe();
        var jira = new NoticeJira(probe);
        await using var host = jira.Start(database);
        await using var replica = jira.Start(database);
        using var owner = Client(host);
        var admin = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, admin, "Avisos privados");
        using var registration = Client(host);
        var author = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var client = Client(host);
        await MembershipInvitation.InviteAsync(database, owner, tenant, author.Email.Value, [], Ct);
        await MembershipInvitation.AcceptByLoginAsync(database, client, author.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);

        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var permissions = services.GetRequiredService<IPermissionService>();
        Assert.Contains(Permissions.Helpdesk.ReadAll, await permissions.GetOrganizationPermissionsAsync(admin.UserId, Ct));
        Assert.DoesNotContain(Permissions.Helpdesk.ReadAll, await permissions.GetOrganizationPermissionsAsync(author.UserId, Ct));
        var db = services.GetRequiredService<ApplicationDbContext>();
        var request = await SubmitPrivateAsync(client, db);
        Assert.Equal(HelpdeskVisibility.Private, request.Visibility);
        Assert.Equal(author.UserId, request.AuthorId);
        await PrepareDeliveryAsync(services, probe, author.UserId, [], admin.UserId, linked: request);
        Assert.NotEqual(probe.Methods[author.UserId].Value, probe.Methods[admin.UserId].Value);
        Assert.Equal(2, await db.Set<HelpdeskNoticePreference>().CountAsync(p => p.Resolution, Ct));

        using var first = Client(host);
        using var second = Client(replica);
        await jira.PublishAsync(new HelpdeskTicketTarget(tenant, request.Id), HelpdeskFactKind.Resolution,
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, first, second);
        await SettledAsync(db, tenant, 1);

        var delivery = await db.Set<HelpdeskNoticeDelivery>().SingleAsync(d => d.RequestId == request.Id, Ct);
        Assert.Equal(author.UserId, delivery.UserId);
        Assert.Equal(request.AuthorPeriodId, delivery.PeriodId);
        var message = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == delivery.MessageId, Ct);
        Assert.Equal(OutboxStatus.Sent, message.Status);
        Assert.Equal(author.UserId, message.UserId);
        var sent = Assert.Single(probe.Sent);
        Assert.Equal(message.Id, sent.Id);
        Assert.Equal(probe.Methods[author.UserId].Value, sent.Phone);
        var path = $"/org/soporte/{request.Id:D}";
        Assert.Equal("https://app.example.test" + path, sent.Link);
        var replies = services.GetRequiredService<IServiceNoticeReply>();
        Assert.Equal(path, await replies.ResolvePathAsync(sent.Id, author.UserId, probe.Methods[author.UserId].Id, Ct));
        Assert.Null(await replies.ResolvePathAsync(sent.Id, admin.UserId, probe.Methods[admin.UserId].Id, Ct));
    }

    private static async Task<HelpdeskRequest> SubmitPrivateAsync(HttpClient author, ApplicationDbContext db)
    {
        using var response = await HelpdeskRequestPersistenceTests.SubmitAsync(author, Guid.NewGuid().ToString("N"), "Consulta privada");
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        while (!await db.Set<HelpdeskTicket>().AnyAsync(t => t.Id == id && t.Status == HelpdeskRequestStatus.InProgress, stop.Token))
            await Task.Delay(100, stop.Token);
        return await db.Set<HelpdeskRequest>().AsNoTracking().SingleAsync(r => r.Id == id, stop.Token);
    }
}
