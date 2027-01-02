using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>El reporte que le armó el Asistente a un operador (ADR 0074, pilar 2): solo de su dueño y sin organización.</summary>
public sealed class PlatformAssistantReport : AssistantReportBase, IGrowsWithoutBound
{
    private PlatformAssistantReport() { }
    private PlatformAssistantReport(Guid id) : base(id) { }

    public static PlatformAssistantReport Create(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId, string dataset, int datasetVersion,
        string query, IReadOnlyCollection<Guid> subjectUserIds, DateTime nowUtc)
    {
        var report = new PlatformAssistantReport(id);
        report.Initialize(conversationId, messageId, ownerUserId, dataset, datasetVersion, query, subjectUserIds, nowUtc);
        return report;
    }
}
