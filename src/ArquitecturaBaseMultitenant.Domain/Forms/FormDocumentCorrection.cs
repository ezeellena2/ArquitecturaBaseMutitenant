using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Dos valores de la misma pregunta que una persona cotejó al revisar un documento.</summary>
public sealed class FormDocumentCorrection : Entity, ITenantOwned
{
    private FormDocumentCorrection() { }

    public Guid TenantId { get; private set; }
    public Guid DocumentId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid FieldId { get; private set; }
    [NotAudited] public string? Proposed { get; private set; }
    [NotAudited] public string? Confirmed { get; private set; }
    public Guid CorrectedByUserId { get; private set; }
    public DateTime CorrectedAtUtc { get; private set; }

    public static FormDocumentCorrection Seal(Guid documentId, Guid definitionId, Guid fieldId, string? proposed, string? confirmed,
        Guid reviewerId, DateTime nowUtc)
    {
        if (documentId == Guid.Empty || definitionId == Guid.Empty || fieldId == Guid.Empty || reviewerId == Guid.Empty)
            throw new ArgumentException("A correction must identify its document, form, field, and reviewer.");
        if (string.Equals(proposed, confirmed, StringComparison.Ordinal))
            throw new ArgumentException("A correction must change the value.");
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        return new FormDocumentCorrection
        {
            DocumentId = documentId,
            DefinitionId = definitionId,
            FieldId = fieldId,
            Proposed = proposed,
            Confirmed = confirmed,
            CorrectedByUserId = reviewerId,
            CorrectedAtUtc = nowUtc,
        };
    }
}
