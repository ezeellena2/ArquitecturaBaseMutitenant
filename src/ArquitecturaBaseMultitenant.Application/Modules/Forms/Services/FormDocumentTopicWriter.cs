using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentTopicWriter(IStructuredMissingFormSink topics)
{
    internal Task RecordAsync(Guid documentId, StructuredDocumentOrigin origin, string? topic, DateTime nowUtc, CancellationToken ct)
    {
        var name = TextNormalizer.Truncate(TextNormalizer.Clean(topic), TextLimits.OrganizationName);
        return name is null ? Task.CompletedTask : topics.RecordAsync(new(documentId, origin.ConversationId, name, name)
        {
            ReporterId = origin.Sender.UserId ?? origin.Sender.ContactId,
            AskedAtUtc = nowUtc,
        }, ct);
    }
}
