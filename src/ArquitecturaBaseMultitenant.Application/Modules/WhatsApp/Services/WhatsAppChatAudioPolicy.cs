using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatAudioPolicy(ITenantContext tenant, WhatsAppAssistantTurnPolicy modules,
    WhatsAppSettingsResolver retention, TimeProvider clock)
{
    internal bool Owns(TranscribeWhatsAppChatAudio job) => job.TenantId is not null
        && tenant.TenantId == job.TenantId && tenant.TenantKind != TenantKind.Personal;

    internal async Task<bool> CanRunAsync(TranscribeWhatsAppChatAudio job, CancellationToken ct) =>
        Owns(job) && await modules.CanRunAsync(ct);

    internal async Task<DateTime> BeforeUtcAsync(CancellationToken ct) =>
        clock.GetUtcNow().UtcDateTime.AddDays(-await retention.OrganizationChatRetentionDaysAsync(ct));
}
