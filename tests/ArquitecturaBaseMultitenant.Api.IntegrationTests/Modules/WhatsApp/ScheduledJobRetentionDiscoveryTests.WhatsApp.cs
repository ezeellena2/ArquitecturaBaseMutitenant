using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Comprobación de descubrimiento previo de <see cref="WhatsAppFlowSessionCleanupJob"/> y <see cref="WhatsAppMessageRetentionJob"/> (KAN-456).</summary>
public sealed partial class ScheduledJobRetentionDiscoveryTests
{
    static partial void AssertWhatsAppDiscovery(
        WebApplicationFactory<Program> host,
        TenantEntrySqlProbe probe,
        Guid ownerUserId,
        IReadOnlyList<Guid> businessTenants,
        DateTime nowUtc,
        List<Func<Task>> checks)
    {
        checks.Add(async () =>
        {
            probe.Arm();
            await RunJobAsync<WhatsAppFlowSessionCleanupJob>(host);
            var flowIdle = probe.Disarm();
            Assert.Empty(flowIdle.EnteredTenants);
            Assert.Contains(
                flowIdle.Commands,
                sql => sql.Contains("list_whatsapp_organizations_with_expired_flow_offers", StringComparison.Ordinal));

            probe.Arm();
            await RunJobAsync<WhatsAppMessageRetentionJob>(host);
            var chatIdle = probe.Disarm();
            Assert.Empty(chatIdle.EnteredTenants);
            Assert.Contains(
                chatIdle.Commands,
                sql => sql.Contains("list_whatsapp_organizations_with_expired_chats", StringComparison.Ordinal));

            var dueFlowTenant = businessTenants[25];
            var dueSessionId = await SeedExpiredFlowOfferAsync(host.Services, dueFlowTenant, ownerUserId, nowUtc);

            probe.Arm();
            await RunJobAsync<WhatsAppFlowSessionCleanupJob>(host);
            var flowSingle = probe.Disarm();
            Assert.Equal([dueFlowTenant], flowSingle.EnteredTenants);
            Assert.Null(await ReadSessionOfferAsync(host.Services, dueFlowTenant, dueSessionId));

            var dueChatTenant = businessTenants[35];
            var (dueChatId, dueMessageId) = await SeedExpiredChatAsync(host.Services, dueChatTenant, nowUtc);

            probe.Arm();
            await RunJobAsync<WhatsAppMessageRetentionJob>(host);
            var chatSingle = probe.Disarm();
            Assert.Equal([dueChatTenant], chatSingle.EnteredTenants);
            await AssertChatContentClearedAsync(host.Services, dueChatTenant, dueChatId, dueMessageId);
        });
    }

    private static async Task<Guid> SeedExpiredFlowOfferAsync(
        IServiceProvider services, Guid tenantId, Guid ownerUserId, DateTime nowUtc)
    {
        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-flow-" + phoneId;
        var channel = WhatsAppChannel.Connect(
            tenantId,
            null,
            phoneId,
            wabaId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Org Flow Discovery",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            nowUtc.AddDays(-5));

        await using (var globalScope = services.CreateAsyncScope())
        {
            await globalScope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                channel.ProtectSecrets(
                    globalScope.ServiceProvider.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, "tok-flow"),
                    null);
                globalScope.ServiceProvider.GetRequiredService<ISecurityEventRepository>().Add(
                    SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Connect WhatsApp flow test", nowUtc.AddDays(-5)));
                globalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Add(channel);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        Guid sessionId = Guid.Empty;
        await using (var scope = services.CreateAsyncScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var customerPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(customerPhone, nowUtc.AddDays(-2));
                var chat = WhatsAppChat.ForCustomer(channel.Id, customerPhone, customer.Id, nowUtc.AddDays(-2));
                var binding = WhatsAppFlowDeprecationTests.PublishedBinding(wabaId, "991100", nowUtc.AddDays(-2));
                var session = WhatsAppFlowSession.CreateForCustomer(
                    chat.Id,
                    customer.Id,
                    ownerUserId,
                    binding.VersionId,
                    1,
                    binding.Id,
                    "Relevamiento",
                    "es-AR",
                    new string('a', 64),
                    nowUtc.AddHours(-30),
                    nowUtc.AddHours(-6),
                    "protected-offer-ciphertext",
                    new string('b', 64));
                sessionId = session.Id;
                db.AddRange(customer, chat, binding, session);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        return sessionId;
    }

    private static async Task<string?> ReadSessionOfferAsync(IServiceProvider services, Guid tenantId, Guid sessionId)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowSession>()
            .AsNoTracking()
            .Where(row => row.Id == sessionId)
            .Select(row => row.ProtectedOffer)
            .SingleAsync(Ct);
    }

    private static async Task<(Guid ChatId, Guid MessageId)> SeedExpiredChatAsync(
        IServiceProvider services, Guid tenantId, DateTime nowUtc)
    {
        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-chat-" + phoneId;
        var channel = WhatsAppChannel.Connect(
            tenantId,
            null,
            phoneId,
            wabaId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Org Chat Discovery",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            nowUtc.AddDays(-120));

        await using (var globalScope = services.CreateAsyncScope())
        {
            await globalScope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                channel.ProtectSecrets(
                    globalScope.ServiceProvider.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, "tok-chat"),
                    null);
                globalScope.ServiceProvider.GetRequiredService<ISecurityEventRepository>().Add(
                    SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Connect WhatsApp chat test", nowUtc.AddDays(-120)));
                globalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Add(channel);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        Guid chatId = Guid.Empty;
        Guid messageId = Guid.Empty;
        var oldUtc = nowUtc.AddDays(-95);
        await using (var scope = services.CreateAsyncScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var customerPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(customerPhone, oldUtc);
                var chat = WhatsAppChat.ForCustomer(channel.Id, customerPhone, customer.Id, oldUtc);
                chat.RecordInbound(oldUtc, "Mensaje vencido de hace 95 días");
                var msg = WhatsAppChatMessage.Inbound(chat.Id, "wamid.old.discovery", "Mensaje vencido de hace 95 días", null, oldUtc);
                chatId = chat.Id;
                messageId = msg.Id;
                db.AddRange(customer, chat, msg);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        return (chatId, messageId);
    }

    private static async Task AssertChatContentClearedAsync(
        IServiceProvider services, Guid tenantId, Guid chatId, Guid messageId)
    {
        await using var scope = services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var preview = await db.Set<WhatsAppChat>().AsNoTracking()
            .Where(row => row.Id == chatId)
            .Select(row => row.LastMessagePreview)
            .SingleAsync(Ct);
        var text = await db.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(row => row.Id == messageId)
            .Select(row => row.Text)
            .SingleAsync(Ct);
        Assert.Null(preview);
        Assert.Null(text);
    }
}
