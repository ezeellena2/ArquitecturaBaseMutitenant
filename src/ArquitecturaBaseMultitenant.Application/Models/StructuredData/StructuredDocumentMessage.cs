namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>Identifica el aviso que el canal debe presentar sin recibir el contenido extraído del documento.</summary>
public enum StructuredDocumentMessageKind
{
    ChooseRecognition, ChooseUnknown, Protected, DailyLimit, TooManyPages, TooManyRows, UnreadablePhoto, SpreadsheetReceived,
    DuplicateProposed, DuplicateConfirmed,
}

public sealed record StructuredDocumentMessage(Guid DocumentId, StructuredDocumentMessageKind Kind,
    IReadOnlyList<string>? Choices = null, int? Count = null, string? Label = null, DateTime? DateUtc = null,
    Guid? RelatedDocumentId = null)
{
    public const int MaxChoices = 9;
    internal IReadOnlyList<string?>? ChoiceIcons { get; init; }
    public override string ToString() => nameof(StructuredDocumentMessage);
}

public sealed record StructuredDocumentSelection(Guid DocumentId, int Position, Guid ChannelId, Guid ConversationId,
    Guid? CompanyId, StructuredRecipient Sender)
{
    public override string ToString() => nameof(StructuredDocumentSelection);
}
