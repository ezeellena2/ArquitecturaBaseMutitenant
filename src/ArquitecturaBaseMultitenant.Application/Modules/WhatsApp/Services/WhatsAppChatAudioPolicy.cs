using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatAudioPolicy(ITenantContext tenant, WhatsAppAssistantTurnPolicy modules,
    WhatsAppSettingsResolver retention, TimeProvider clock)
{
    internal bool Owns(TranscribeWhatsAppChatAudio job) => job.TenantId is not null
        && tenant.TenantId == job.TenantId && tenant.TenantKind != TenantKind.Personal;

    internal bool Owns(TranscribeWhatsAppChatAudios turn) => turn.TenantId is not null
        && tenant.TenantId == turn.TenantId && tenant.TenantKind != TenantKind.Personal;

    /// <summary>Si el alcance activo es de una organización, la que puede tener audios esperando su turno.</summary>
    internal bool OwnsScope() => OrganizationInScope() is not null;

    internal Guid? OrganizationInScope() => tenant.TenantKind == TenantKind.Personal ? null : tenant.TenantId;

    internal async Task<bool> CanRunAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        Owns(job) && await modules.CanRunAsync(ct);

    internal async Task<DateTime> BeforeUtcAsync(CancellationToken ct) =>
        clock.GetUtcNow().UtcDateTime.AddDays(-await retention.OrganizationChatRetentionDaysAsync(ct));
}
