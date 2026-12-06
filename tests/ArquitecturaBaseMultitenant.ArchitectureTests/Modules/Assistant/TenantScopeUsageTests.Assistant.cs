namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Los workers del asistente que corren por organización.</summary>
public sealed partial class TenantScopeUsageTests
{
    static partial void ContributeAssistantTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.AssistantTurnWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention.AssistantRetentionWorker");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention.AssistantSnapshotRetentionWorker");
    }
}
