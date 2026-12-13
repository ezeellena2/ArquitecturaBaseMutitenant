using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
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

public sealed record StructuredActionDocument(Guid FileId, string FileName, Guid? LocationAccountId = null)
{
    public override string ToString() => nameof(StructuredActionDocument);
}

public sealed record StructuredActionMessage(Guid Key, StructuredRecipient Recipient, string Text,
    StructuredActionTemplateInput? Template = null, StructuredActionDocument? Document = null,
    StructuredActionLocation? Location = null, StructuredActionNotice? Notice = null, Guid? OrganizationRoleId = null,
    Guid? RecordId = null)
{
    public StructuredDocumentOrigin? DocumentOrigin { get; init; }

    public override string ToString() => nameof(StructuredActionMessage);
}

public sealed record StructuredActionLocation(Guid RecordId, Guid? AccountId);

public sealed record StructuredActionNotice(string FormName, bool Stalled = false)
{
    public override string ToString() => nameof(StructuredActionNotice);
}

public sealed record StructuredActionReach(bool HasChat, DateTime? WindowOpenUntilUtc, string? AccountCulture = null);

public sealed record StructuredActionReceipt(Guid Key, Guid? OutboxMessageId = null, Guid? LocationAccountId = null);

public enum StructuredActionDeliveryState { Pending, Sent, Delivered, Read, Failed, Unconfirmed }

public sealed record StructuredActionState(Guid Key, StructuredActionDeliveryState State, string? FailureCode,
    Guid? ReviewedBy, DateTime? ReviewedAtUtc);

public static class StructuredActionErrors
{
    public const string NoConversationCode = "StructuredAction.Conversation.NotFound";
    public const string WindowClosedCode = "StructuredAction.Delivery.WindowClosed";
    public const string TemplateUnavailableCode = "StructuredAction.Delivery.TemplateUnavailable";
    public const string NoLongerInRoleCode = "StructuredAction.Delivery.NoLongerInRole";
    /// <summary>La respuesta del aviso se anuló o se corrigió mientras esperaba en la cola: no sale y queda «No aplica».</summary>
    public const string RecordNotCurrentCode = "StructuredAction.Delivery.RecordNotCurrent";
    public static readonly Error NoConversation = Error.NotFound(NoConversationCode, "No chat is available for this recipient.");
    public static readonly Error WindowClosed = Error.Conflict(WindowClosedCode, "The chat window is closed.");
    public static readonly Error TemplateUnavailable = Error.Conflict(TemplateUnavailableCode, "The approved template is unavailable.");
}
