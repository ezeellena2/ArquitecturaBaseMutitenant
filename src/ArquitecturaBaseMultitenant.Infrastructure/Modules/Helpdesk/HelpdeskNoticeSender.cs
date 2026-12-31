using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Ubica el envío por la reserva del outbox y reconstruye su alcance en un contexto aislado.</summary>
internal sealed class HelpdeskNoticeSender(TenantJobRunner tenants) : IChannelReceiptSender, IServiceNoticeReply
{
    public string Key => IHelpdeskNoticeDeliveryRepository.Channel;

    public Task SendAsync(string payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The reserved message is required.");

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
        Task.FromResult(Revoked());

    public async Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId,
        CancellationToken cancellationToken)
    {
        if (organizationId is not { } id || !Guid.TryParseExact(payload, "N", out var episode)) return Revoked();
        return await tenants.RunInScopeAsync(null, async (services, ct) =>
        {
            using var organization = services.GetRequiredService<ITenantScope>().Enter(id, TenantKind.Business);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var owner = await db.OutboxMessages.AsNoTracking()
                .Where(row => row.Id == messageId && row.TenantId == id && row.Channel == Key && row.Status == OutboxStatus.Pending)
                .Select(row => row.UserId).SingleOrDefaultAsync(ct);
            if (owner is not { } userId) return Revoked();
            var reader = services.GetRequiredService<HelpdeskNoticeAudienceReader>();
            var target = await reader.FindAsync(messageId, userId, ct);
            if (target is null || target.Episode != episode) return Revoked();
            var channel = services.GetServices<IChannelSender>().SingleOrDefault(sender => sender.Key == "whatsapp");
            if (channel is not IChannelReceiptSender transport)
                return OutboxDeliveryReceipt.Rejected("ServiceNotice.Unavailable", retryable: false);
            return await services.GetRequiredService<IServiceNoticeSender>().SendAsync(target,
                services.GetRequiredService<IHelpdeskNoticePolicy>(), transport, ct);
        }, cancellationToken);
    }

    public async Task<string?> ResolvePathAsync(Guid outboxMessageId, Guid userId, Guid phoneMethodId, CancellationToken ct)
    {
        if (phoneMethodId == Guid.Empty || userId == Guid.Empty) return null;
        var tenantId = await tenants.RunInScopeAsync(null, (services, token) =>
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .Where(row => row.Id == outboxMessageId && row.Channel == Key && row.Status == OutboxStatus.Sent && row.UserId == userId)
                .Select(row => row.TenantId).SingleOrDefaultAsync(token), ct);
        if (tenantId is not { } id) return null;
        return await tenants.RunInScopeAsync<string?>(null, async (services, token) =>
        {
            using var organization = services.GetRequiredService<ITenantScope>().Enter(id, TenantKind.Business);
            var reader = services.GetRequiredService<HelpdeskNoticeAudienceReader>();
            var target = await reader.FindAsync(outboxMessageId, userId, token);
            return target is null ? null : await services.GetRequiredService<IHelpdeskNoticePolicy>()
                .ReplyLinkAsync(target, userId, token, phoneMethodId);
        }, ct);
    }

    private static OutboxDeliveryReceipt Revoked() => OutboxDeliveryReceipt.Rejected("ServiceNotice.Revoked", retryable: false);
}
