namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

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
    public override string ToString() => nameof(StructuredDocumentMessage);
}

public sealed record StructuredDocumentSelection(Guid DocumentId, int Position, Guid ChannelId, Guid ConversationId,
    Guid? CompanyId, StructuredRecipient Sender)
{
    public override string ToString() => nameof(StructuredDocumentSelection);
}
