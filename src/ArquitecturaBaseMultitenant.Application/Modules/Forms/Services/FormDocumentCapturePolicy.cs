using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Vuelve a comprobar el origen sellado por el canal al confirmar un documento.</summary>
internal static class FormDocumentCapturePolicy
{
    internal static bool MatchesSource(FormDocument document, StructuredRecordCapture capture, Guid definitionId, Guid? attachmentFieldId) =>
        capture.SourceDocumentId == document.Id
        && capture.SourceConversationId == document.ConversationId
        && capture.SourceKey == StructuredRecordCapture.DocumentSourceKey(document.Id)
        && document.DefinitionId == definitionId
        && document.VersionId == capture.VersionId
        && (capture.SourceAttachmentFieldId is null || capture.SourceAttachmentFieldId == attachmentFieldId)
        && MatchesSender(document, capture.Respondent);

    internal static bool CanConfirm(FormDocument document, DateTime nowUtc, int? proposedExpiryDays = null) =>
        document.State == FormDocumentState.Proposed && document.RecordId is null && document.DuplicateOfId is null
        && !document.IsSpreadsheetContainer
        && document.ProposalExpiryUtc(proposedExpiryDays ?? FormDocumentLimits.Defaults.ProposedExpiryDays) > nowUtc;

    private static bool MatchesSender(FormDocument document, StructuredRecipient respondent) => document.Inbox switch
    {
        FormDocumentInbox.Internal => respondent.Kind == StructuredRecipientKind.Member
            && respondent.UserId is { } user && document.SenderUserId == user,
        FormDocumentInbox.Customers => respondent.Kind == StructuredRecipientKind.Contact
            && respondent.ContactId is { } contact && document.SenderContactId == contact,
        _ => false,
    };
}
