using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public sealed record StructuredDocumentOfferReference(Guid DocumentId, DateTime ProposedAtUtc)
{
    public override string ToString() => nameof(StructuredDocumentOfferReference);
}

public sealed record StructuredDocumentBatchRow(int Position, int Count);

/// <summary>Explicación ligada a la versión vigente, la propuesta y el canal del documento que la originó.</summary>
public sealed record StructuredDocumentOfferExplanation(Guid VersionId, DateTime ProposedAtUtc, Guid ChannelId, string Text)
{
    public override string ToString() => nameof(StructuredDocumentOfferExplanation);
}

public sealed record StructuredDocumentResendSource(Guid DocumentId, Guid ConversationId, Guid ChannelId, Guid VersionId,
    Guid AttachmentFieldId, StructuredRecipient Recipient)
{
    public override string ToString() => nameof(StructuredDocumentResendSource);
}

public sealed record StructuredDocumentOffer(StructuredDocumentOfferReference Source, StructuredDocumentOrigin Origin,
    Guid DefinitionId, Guid VersionId, int VersionNumber, string Name, IReadOnlyList<StructuredCapturedValue> Prefill,
    IReadOnlyDictionary<Guid, string> PrefillLabels, StructuredDocumentAttachment? Attachment)
{
    public string? Summary { get; init; }
    public string? Explanation { get; init; }
    public StructuredDocumentBatchRow? Spreadsheet { get; init; }
    public override string ToString() => nameof(StructuredDocumentOffer);
}
