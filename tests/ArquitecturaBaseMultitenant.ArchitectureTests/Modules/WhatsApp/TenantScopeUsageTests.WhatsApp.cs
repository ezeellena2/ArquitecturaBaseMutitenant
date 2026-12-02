namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// La cola de entrada procesa lo de una organización en su scope, como esa organización: el vínculo es un dato compartido. La
/// de salida mira, en el alcance de su organización, si la difusión de un mensaje sigue sin pausa ni cancelación (KAN-54).
/// </summary>
public sealed partial class TenantScopeUsageTests
{
    static partial void ContributeAccessInitializerCallers(HashSet<string> declared) =>
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound.WhatsAppInboundProcessor");

    static partial void ContributeWhatsAppTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention.WhatsAppMessageRetentionWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppBroadcastWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppCloudClient");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppTemplateSyncWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppWaitingNoticeWorker");
    }
}
