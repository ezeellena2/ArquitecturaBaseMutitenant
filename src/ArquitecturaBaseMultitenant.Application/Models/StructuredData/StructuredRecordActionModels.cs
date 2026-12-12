using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public sealed record StructuredActionTemplate(Guid Id, string Name, string Language, bool DocumentHeader,
    IReadOnlyList<string> VariableLabels)
{
    public override string ToString() => nameof(StructuredActionTemplate);
}

public sealed record StructuredActionTemplateInput(Guid TemplateId, IReadOnlyList<string> Variables)
{
    public override string ToString() => nameof(StructuredActionTemplateInput);
}

public sealed record StructuredActionDocument(Guid FileId, string FileName)
{
    public override string ToString() => nameof(StructuredActionDocument);
}

public sealed record StructuredActionMessage(Guid Key, StructuredRecipient Recipient, string Text,
    StructuredActionTemplateInput? Template = null, StructuredActionDocument? Document = null)
{
    public override string ToString() => nameof(StructuredActionMessage);
}

public sealed record StructuredActionReach(bool HasChat, DateTime? WindowOpenUntilUtc);

public sealed record StructuredActionReceipt(Guid Key, Guid? OutboxMessageId = null);

public enum StructuredActionDeliveryState { Pending, Sent, Failed, Unconfirmed }

public sealed record StructuredActionState(Guid Key, StructuredActionDeliveryState State, string? FailureCode,
    Guid? ReviewedBy, DateTime? ReviewedAtUtc);

public static class StructuredActionErrors
{
    public const string NoConversationCode = "StructuredAction.Conversation.NotFound";
    public const string WindowClosedCode = "StructuredAction.Delivery.WindowClosed";
    public static readonly Error NoConversation = Error.NotFound(NoConversationCode, "No chat is available for this recipient.");
    public static readonly Error WindowClosed = Error.Conflict(WindowClosedCode, "The chat window is closed.");
}
