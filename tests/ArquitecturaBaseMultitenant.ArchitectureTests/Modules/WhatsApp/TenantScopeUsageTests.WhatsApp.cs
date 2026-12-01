namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>La cola de entrada procesa lo de una organización en su scope, como esa organización: el vínculo es un dato compartido.</summary>
public sealed partial class TenantScopeUsageTests
{
    static partial void ContributeAccessInitializerCallers(HashSet<string> declared) =>
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound.WhatsAppInboundProcessor");

    static partial void ContributeWhatsAppTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention.WhatsAppMessageRetentionWorker");
        // KAN-82: después del commit de una suspensión de Plataforma, una organización por vez y sin transacción abierta.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppAccountSuspensionObserver");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppBroadcastWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppTemplateSyncWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppWaitingNoticeWorker");
    }
}
