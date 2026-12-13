namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Cierre técnico durable del worker de publicación de Formularios cuando la cuenta que inició la publicación deja de ser válida
/// antes o durante el trabajo de fondo (E14, B5; molde <c>AssistantTurnWorker</c>).
/// </summary>
public sealed partial class TenantScopeUsageTests
{
    static partial void ContributeFormsTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormPublicationRunner");
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormActionSafetyNetParticipant");
        // Descubre organizaciones con documentos vencidos y las procesa por lotes con presupuesto de tiempo.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention.FormDocumentRetentionJob");
    }
}
