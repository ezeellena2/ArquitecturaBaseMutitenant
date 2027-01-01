using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Resuelve las opciones de la cuenta verificada sin entrar en otra organización en la transacción de entrada.</summary>
internal sealed class HelpdeskChatRouteResolver(IEnumerable<IServiceRequestContactReader> sources, IUserTenantAccessReader accesses,
    IHelpdeskChatScope scope, IHelpdeskSettingsReader settings, TimeProvider clock)
{
    public async Task<HelpdeskChatRoute?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct)
    {
        if (channelId == Guid.Empty || chatId == Guid.Empty || sources.SingleOrDefault() is not { } contacts) return null;
        var row = await contacts.ReadAsync(channelId, chatId, ct);
        if (row?.ChatId != chatId || row.Contact.ChannelId != channelId
            || row.Contact is not { UserId: { } userId, MethodId: { } methodId, VerifiedAtUtc: { } verified }
            || userId == Guid.Empty || methodId == Guid.Empty || verified.Kind != DateTimeKind.Utc
            || verified > clock.GetUtcNow().UtcDateTime) return null;

        var organizations = new List<HelpdeskChatOrganization>();
        foreach (var candidate in await accesses.ListForUserAsync(userId, ct))
        {
            if (candidate is not { Kind: TenantKind.Business, TenantStatus: TenantStatus.Active, MemberStatus: MemberStatus.Active }
                || candidate.TenantId == Guid.Empty || row.ManagedByTenantId is { } owner && owner != candidate.TenantId) continue;
            var period = await CurrentPeriodAsync(userId, candidate.TenantId, ct);
            if (period is { } id) organizations.Add(new(candidate.TenantId, id, candidate.Name, candidate.Slug));
        }

        var limit = (await settings.FindAsync(ct))?.MaxCaptures ?? HelpdeskSettingsLimits.DefaultCaptures;
        if (row != await contacts.ReadAsync(channelId, chatId, ct)) return null;
        ct.ThrowIfCancellationRequested();
        return new(channelId, chatId, true, new(userId, methodId, verified, organizations, limit));
    }

    private async Task<Guid?> CurrentPeriodAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var result = await scope.ReadPeriodAsync(tenantId, (linked, token) =>
            linked.RunForLinkedAccountAsync<HelpdeskAccessGuard, Guid>(userId, async (guard, inner) =>
            {
                var grant = await guard.CheckRequesterAsync(inner);
                if (grant.IsFailure) return grant.Error;
                return grant.Value.UserId == userId && grant.Value.TenantId == tenantId
                    ? grant.Value.PeriodId : HelpdeskAccessGuard.Forbidden;
            }, token), ct);
        return result.IsSuccess && result.Value != Guid.Empty ? result.Value : null;
    }
}
