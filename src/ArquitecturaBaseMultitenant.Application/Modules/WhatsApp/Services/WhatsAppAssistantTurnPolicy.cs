using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantTurnPolicy(WhatsAppModulePolicy modules, ITenantContext tenant)
{
    /// <summary>La organización del alcance activo, la que puede tener ráfagas esperando su turno; null en uno personal.</summary>
    internal Guid? OrganizationInScope() => tenant.TenantKind == TenantKind.Personal ? null : tenant.TenantId;

    internal bool Owns(RunWhatsAppAssistantTurns turn) => turn.TenantId is not null && turn.TenantId == OrganizationInScope();

    /// <summary>Cada cuánto vuelve el turno durante un corte técnico. La configuración no avisa cuando termina.</summary>
    internal static readonly TimeSpan PauseDelay = TimeSpan.FromMinutes(1);

    /// <summary>Con un corte técnico la ráfaga espera: no es un módulo apagado, que la descarta.</summary>
    internal bool IsPaused => modules.IsTemporarilyPaused;

    internal async Task<bool> CanRunAsync(CancellationToken ct) =>
        await modules.IsCurrentEnabledAsync(ct) && await modules.IsAssistantCurrentEnabledAsync(ct);

    /// <summary>Alcanza con WhatsApp: es un texto fijo que no escribe el asistente.</summary>
    internal Task<bool> CanReplyAsync(CancellationToken ct) => modules.IsCurrentEnabledAsync(ct);

    internal static bool IsCurrent(WhatsAppChat chat, RunWhatsAppAssistantTurn message) =>
        chat.AssistantTeamMenuOutboxId is null && chat.IsAssistantBurstCurrent(message.MessageId, message.DueAtUtc, message.Manual);
}
