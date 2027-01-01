using System.Collections.Concurrent;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>X3 y X5. Solo el transporte y la ventana son simulados. La reserva, el permiso y la aceptación pasan por la aplicación.</summary>
public sealed partial class HelpdeskNoticeSettingsHttpTests
{
    [Fact]
    public async Task A_resolved_episode_reaches_each_eligible_participant_once_and_only_the_recipient_can_follow_the_link()
    {
        // El procesador reclama por canal. Esta base no comparte mensajes con los demás casos de la colección.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var probe = new PhoneProbe();
        using var host = isolated.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(probe.Install);
        });
        using var client = Client(host);
        var author = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, author, "Avisos de resolución");
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var follower = await AddAsync("Participante");
        var muted = await AddAsync("Silencio");
        var removed = await AddAsync("Teléfono retirado");
        var outsider = await AddAsync("Sin adhesión");
        var permissions = await services.GetRequiredService<IPermissionService>().GetOrganizationPermissionsAsync(follower, Ct);
        Assert.Contains(Permissions.Helpdesk.Request, permissions);
        Assert.DoesNotContain(Permissions.Helpdesk.ReadAll, permissions);
        var id = await PrepareDeliveryAsync(services, probe, author.UserId, [follower, muted, removed], outsider);
        await ResolveAsync(services, id);
        var messages = await CheckReservationsAsync(services, id, tenant, [author.UserId, follower, muted, removed]);
        await ChangeRecipientsAsync(services, id, muted, probe.Methods[removed].Id);

        await DispatchNoticesAsync(host.Services, messages.Count);
        Assert.Equal(2, probe.Sent.Count);
        foreach (var user in new[] { author.UserId, follower })
        {
            var sent = Assert.Single(probe.Sent, row => row.Id == messages[user]);
            Assert.Equal(probe.Methods[user].Value, sent.Phone);
            Assert.Equal($"https://app.example.test/org/soporte/{id:D}", sent.Link);
        }
        await CheckRepliesAsync(services, id, messages, probe, follower, outsider, muted, removed);
        await CheckRemovalAsync(services, follower, messages[follower], probe.Methods[follower].Id, messages[author.UserId]);

        async Task<Guid> AddAsync(string name)
        {
            var member = await OrganizationJourney.AddNamedMemberAsync(isolated, tenant, name, Ct);
            return (await services.GetRequiredService<IMemberReader>().FindUserIdAsync(member, Ct))!.Value;
        }
    }

    private static async Task CheckRemovalAsync(IServiceProvider services, Guid user, Guid messageId, Guid methodId,
        Guid authorMessageId)
    {
        var routes = Assert.Single(services.GetServices<IWhatsAppServiceNoticeReader>(), reader => reader is not PhoneProbe);
        Assert.Equal(methodId, (await routes.ReadAsync(user, Ct))?.VerifiedPhoneMethodId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var period = await db.Set<HelpdeskNoticeDelivery>().Where(row => row.MessageId == messageId)
            .Select(row => row.PeriodId).Distinct().SingleAsync(Ct);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await services.GetRequiredService<IHelpdeskAccountDeletionCleanupRepository>()
                .RemoveParticipationAsync(user, period, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        Assert.False(await db.Set<HelpdeskNoticePreference>().AnyAsync(row => row.UserId == user, Ct));
        Assert.False(await db.Set<HelpdeskNoticeDelivery>().AnyAsync(row => row.MessageId == messageId, Ct));
        Assert.True(await db.Set<HelpdeskNoticeDelivery>().AnyAsync(row => row.MessageId == authorMessageId, Ct));
        Assert.Null(await services.GetRequiredService<IServiceNoticeReply>().ResolvePathAsync(messageId, user, methodId, Ct));
    }

    private static async Task<Guid> PrepareDeliveryAsync(IServiceProvider services, PhoneProbe probe, Guid author,
        Guid[] followers, Guid outsider, string jiraId = "98031", HelpdeskRequest? linked = null)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var reader = services.GetRequiredService<IMemberReader>();
        var periods = new Dictionary<Guid, Guid>();
        foreach (var user in followers.Append(author).Append(outsider))
            periods[user] = (await reader.FindByUserIdAsync(user, Ct))!.PeriodId!.Value;
        var request = linked ?? HelpdeskRequest.Create(author, periods[author], HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Pedido compartido", "Detalle interno", HelpdeskVisibility.Shared, now.AddHours(-1)).Value;
        if (linked is null) Assert.True(request.LinkTicket(jiraId, "SOP-" + jiraId, now.AddMinutes(-5)));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            if (linked is null)
                services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            foreach (var user in followers) db.Add(HelpdeskParticipant.ForFollower(request, user, periods[user]));
            foreach (var (user, period) in periods)
            {
                var method = LoginMethod.CreatePhone(user, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value);
                Assert.True(method.Verify(now).IsSuccess);
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                probe.Methods.Add(user, method);
                db.Add(HelpdeskNoticePreference.Create(user, period, true, true, false));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return request.Id;
    }

    private static async Task ResolveAsync(IServiceProvider services, Guid id)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
            [new("78", "Respuesta al pedido", now.AddMinutes(-1), now.AddMinutes(-1), null)],
            [new("81", HelpdeskRequestStatus.Resolved, now)], true);
        var writer = services.GetRequiredService<HelpdeskHistoryWriter>();
        foreach (var first in new[] { true, false })
        {
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var request = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(id, token);
                Assert.NotNull(request);
                Assert.Equal(first, await writer.ApplyAsync(request, page, now, token));
                if (first) Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
                Assert.Equal(HelpdeskRequestStatus.Resolved, request.Status);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }
    }

    private static async Task<Dictionary<Guid, Guid>> CheckReservationsAsync(IServiceProvider services, Guid id,
        Guid tenant, Guid[] expected)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var rows = await db.Set<HelpdeskNoticeDelivery>().AsNoTracking().Where(row => row.RequestId == id).ToArrayAsync(Ct);
        var messages = await db.OutboxMessages.AsNoTracking().Where(row => row.TenantId == tenant &&
            row.Channel == IHelpdeskNoticeDeliveryRepository.Channel).ToDictionaryAsync(row => row.UserId!.Value, row => row.Id, Ct);
        Assert.Equal(expected.Order(), messages.Keys.Order());
        Assert.Equal(2 * expected.Length, rows.Length);
        foreach (var user in expected)
            Assert.Equal(2, rows.Count(row => row.UserId == user && row.MessageId == messages[user]));
        return messages;
    }

    private static async Task ChangeRecipientsAsync(IServiceProvider services, Guid id, Guid muted, Guid revoked)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var changed = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var participant = await db.Set<HelpdeskParticipant>().SingleAsync(row => row.RequestId == id && row.UserId == muted, token);
            participant.SetMute(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(1));
            db.LoginMethods.Remove(await db.LoginMethods.SingleAsync(row => row.Id == revoked, token));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(changed.IsSuccess);
    }

    private static async Task DispatchNoticesAsync(IServiceProvider root, int count)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var sender = Assert.Single(services.GetServices<IChannelSender>(), row => row.Key == IHelpdeskNoticeDeliveryRepository.Channel);
        Assert.IsAssignableFrom<IChannelReceiptSender>(sender);
        var processor = services.GetRequiredService<OutboxDeliveryProcessor>();
        for (var i = 0; i < count; i++) Assert.Equal(1, await processor.ProcessOnceAsync([sender], Ct));
        Assert.Equal(0, await processor.ProcessOnceAsync([sender], Ct));
    }

    private static async Task CheckRepliesAsync(IServiceProvider services, Guid request, Dictionary<Guid, Guid> messages,
        PhoneProbe probe, Guid follower, Guid outsider, Guid muted, Guid removed)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var ids = messages.Values.ToArray();
        var states = await db.OutboxMessages.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Status, Ct);
        Assert.Equal(OutboxStatus.Sent, states[messages[follower]]);
        Assert.Equal(OutboxStatus.Failed, states[messages[muted]]);
        Assert.Equal(OutboxStatus.Failed, states[messages[removed]]);
        var reply = services.GetRequiredService<IServiceNoticeReply>();
        var accepted = messages[follower];
        var method = probe.Methods[follower].Id;
        Assert.Equal($"/org/soporte/{request:D}", await reply.ResolvePathAsync(accepted, follower, method, Ct));
        Assert.Null(await reply.ResolvePathAsync(accepted, outsider, probe.Methods[outsider].Id, Ct));
        Assert.Null(await reply.ResolvePathAsync(accepted, follower, probe.Methods[outsider].Id, Ct));
        Assert.Null(await reply.ResolvePathAsync(messages[muted], muted, probe.Methods[muted].Id, Ct));
    }

    // Conserva la ruta previa incluso cuando se revoca el método en la base. La lectura final de Soporte debe denegarla.
    private sealed class PhoneProbe : IChannelReceiptSender, IWhatsAppServiceNoticeReader
    {
        private readonly string number = WhatsAppAttentionJourney.NewNumberId();
        public string Key => "whatsapp";
        public Dictionary<Guid, LoginMethod> Methods { get; } = [];
        public ConcurrentQueue<(Guid Id, string Phone, string? Link, string Template)> Sent { get; } = new();
        public Func<WhatsAppServiceNoticeRouteRow, CancellationToken, Task<WhatsAppServiceNoticeRouteRow?>>? Route { get; set; }

        public void Install(IServiceCollection services)
        {
            var original = Assert.Single(services, item => item.ServiceType == typeof(IChannelSender)
                && item.ImplementationType == typeof(WhatsAppChannelSender));
            services.Remove(original);
            services.AddSingleton<IChannelSender>(this);
            services.AddSingleton<IWhatsAppServiceNoticeReader>(this);
        }

        public Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct)
        {
            var method = Methods[userId];
            var row = new WhatsAppServiceNoticeRouteRow(userId, number, method.Value, method.Id,
                method.VerifiedAtUtc, false, "es", new Uri("https://app.example.test"));
            return Route is null ? Task.FromResult<WhatsAppServiceNoticeRouteRow?>(row) : Route(row, ct);
        }

        public Task SendAsync(string payload, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("An outbox receipt is required.");

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The reserved message id is required.");

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId,
            CancellationToken cancellationToken)
        {
            Assert.Null(organizationId);
            var sent = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload);
            Assert.NotNull(sent);
            Sent.Enqueue((messageId, sent.To, sent.LinkUrl, sent.TemplateName));
            return Task.FromResult(OutboxDeliveryReceipt.Accepted($"test-{messageId:N}", number, "Interactive"));
        }
    }
}
