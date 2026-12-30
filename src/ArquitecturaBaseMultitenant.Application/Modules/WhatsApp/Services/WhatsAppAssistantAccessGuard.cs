using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Decide en cada uso si el permiso del chat sigue vigente y por dónde se puede responder.</summary>
internal sealed class WhatsAppAssistantAccessGuard(ITenantContext tenant, IWhatsAppAssistantAccessReader reader,
    IEnumerable<IEmployeeAssistantAccess> assistants, IFeatureService features, TimeProvider clock)
{
    internal async Task<WhatsAppAssistantAccessRow?> CheckAsync(Guid chatId, Guid userId, WhatsAppAssistantGrant? expected, CancellationToken ct)
    {
        if (tenant.TenantId is not { } organization || organization == Guid.Empty || tenant.TenantKind != TenantKind.Business
            || chatId == Guid.Empty || userId == Guid.Empty || assistants.SingleOrDefault() is not { } assistant
            || !await features.IsEnabledAsync(WhatsAppFeature.Key, ct))
            return null;

        var current = await reader.FindAsync(chatId, ct);
        if (current is not { TakenOrRequested: false, Grant: var grant }
            || grant.TenantId != organization || grant.ChatId != chatId || grant.UserId != userId
            || grant.PeriodId == Guid.Empty || grant.PhoneId == Guid.Empty
            || grant.AllowedAtUtc > clock.GetUtcNow().UtcDateTime || expected is not null && expected != grant)
            return null;

        return await assistant.CanUseAsync(userId, ct) && tenant.TenantId == organization
            && tenant.TenantKind == TenantKind.Business ? current : null;
    }

    internal DateTime? PendingQuestion(DateTime? inboundAtUtc)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return inboundAtUtc <= nowUtc && inboundAtUtc > nowUtc.AddHours(-1) ? inboundAtUtc : null;
    }
}
