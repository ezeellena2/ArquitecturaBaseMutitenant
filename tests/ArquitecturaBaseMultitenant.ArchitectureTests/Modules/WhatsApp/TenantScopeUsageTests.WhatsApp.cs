namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// La cola de entrada procesa lo de una organización en su scope, como esa organización: el vínculo es un dato compartido. La
/// de salida mira, en el alcance de su organización, si la difusión de un mensaje sigue sin pausa ni cancelación (KAN-54).
/// </summary>
public sealed partial class TenantScopeUsageTests
{
    static partial void ContributeTenantScopeCallers(HashSet<string> declared)
    {
        // B17: el teléfono de un chat con vínculo propio y membresía activa se lee desde otro scope, sin mover el de la cuenta.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.PersonalWhatsAppChatReader");
        // Trabajo 11: la recuperación de Plataforma deja una señal en cada organización, sin transacciones compartidas.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppWaitingNoticeTriggerService");
        // Trabajo 11: el canal de correo revisa sin organización. El control de «Chats esperando» entra a la del mensaje, sin transacción
        // abierta, y solo lee si sigue activa, si WhatsApp está prendido y si esa persona puede atender.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppWaitingDeliveryPolicy");
        // Trabajo 13: al arrancar, la señal de Plataforma le deja una a cada organización con un retiro de Flows abierto. Entra a una por
        // vez, sin transacción abierta, y solo para guardar esa señal.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppFlowDeprecationTriggerService");
        // E2: la persona lo permite también desde Personal. La señal de Plataforma entra a la organización de ese chat, sin transacción abierta.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppPersonQuestionService");
        // Trabajo 12: una señal de Plataforma por cada organización cuyas difusiones cambian. Entra a esa sola, sin transacción abierta.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppBroadcastTriggerService");
    }

    static partial void ContributeClassifiedTenantScopeCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppFormActionMirrorService");
        // E2: el permiso del Asistente se decide también desde Personal. Lee en la organización del vínculo propio, en otro alcance.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.WhatsAppAssistantOrganizationScope");
    }

    static partial void ContributeAccessInitializerCallers(HashSet<string> declared) =>
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound.WhatsAppInboundDrain");

    static partial void ContributeWhatsAppTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention.WhatsAppMessageRetentionJob");
        // KAN-82: después del commit de una suspensión de Plataforma, una organización por vez y sin transacción abierta.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppAccountSuspensionObserver");
        // KAN-669 (ADR 0080 §4): reencola el turno de descargas perdido, solo en las organizaciones que descubre con vencidos.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppChatMediaRescueJob");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppCloudClient");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppFlowSessionCleanupJob");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppTemplateSyncJob");
        // KAN-705 y KAN-706 (ADR 0080 §4): reencola los turnos perdidos del asistente, de las transcripciones y de las copias
        // de avisos, solo en las organizaciones que descubre con vencidos.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppTurnRescueJob");
    }
}
