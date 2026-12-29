namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El rescate solo entra en organizaciones descubiertas con pedidos que quedaron sin sincronizar.</summary>
public sealed partial class TenantScopeUsageTests
{
    // B6. Solo después de verificar la firma y localizar el vínculo en la bandeja central.
    static partial void ContributeHelpdeskScopeCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskWebhookService");
        // B7. Solo organizaciones descubiertas por la función de vencimientos, también si están suspendidas.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskRetentionService");
    }

    static partial void ContributeHelpdeskTenantJobRunnerCallers(HashSet<string> declared) =>
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskSafetyNetParticipant");
}
