namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>El aviso del canal contiene referencias de la organización activa y el instante observado. El archivo queda en su almacén.</summary>
public sealed record StructuredIncomingDocument(Guid FileId, Guid ConversationId, Guid MessageId,
    StructuredConversationInbox Inbox, StructuredRecipient Sender, DateTime ReceivedAtUtc)
{
    public Guid? CompanyId { get; init; }
    public Guid? ChannelId { get; init; }

    public override string ToString() => nameof(StructuredIncomingDocument);
}

public sealed record StructuredDocumentReceipt(Guid DocumentId);
