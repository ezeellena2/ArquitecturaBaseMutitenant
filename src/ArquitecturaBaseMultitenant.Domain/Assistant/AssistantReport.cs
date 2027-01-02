namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>El reporte de un turno en una organización (ADR 0074, pilar 2): privado de su dueño y con RLS.</summary>
public sealed class AssistantReport : AssistantReportBase, IAssistantMessageItem
{
    private AssistantReport() { }
    private AssistantReport(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }

    public static AssistantReport Create(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId, string dataset, int datasetVersion,
        string query, IReadOnlyCollection<Guid> subjectUserIds, DateTime nowUtc)
    {
        var report = new AssistantReport(id);
        report.Initialize(conversationId, messageId, ownerUserId, dataset, datasetVersion, query, subjectUserIds, nowUtc);
        return report;
    }
}
