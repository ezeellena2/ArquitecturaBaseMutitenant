using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentCapturePolicyTests
{
    [Theory]
    [InlineData(FormDocumentInbox.Internal)]
    [InlineData(FormDocumentInbox.Customers)]
    public void A_document_reply_matches_only_its_sealed_conversation_version_and_sender(FormDocumentInbox inbox)
    {
        var now = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);
        var sender = Guid.CreateVersion7();
        var definition = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        var field = Guid.CreateVersion7();
        var internalInbox = inbox == FormDocumentInbox.Internal;
        var document = FormDocument.Receive(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), inbox,
            internalInbox ? sender : null, internalInbox ? null : sender, now);
        Assert.True(document.BeginRead("[]", now));
        Assert.True(document.FinishClassified("hash", "{}", [definition], null, now));
        var extraction = document.ChooseReadCandidate(definition, version, now);
        Assert.NotNull(extraction);
        Assert.True(document.FinishExtracted(extraction.Value, "[]", now));
        var respondent = internalInbox ? StructuredRecipient.Member(sender) : StructuredRecipient.Contact(sender);
        var capture = new StructuredRecordCapture(StructuredRecordCapture.DocumentSourceKey(document.Id), definition,
            version, respondent, now, [])
        {
            SourceDocumentId = document.Id,
            SourceConversationId = document.ConversationId,
            SourceAttachmentFieldId = field,
        };

        Assert.True(FormDocumentCapturePolicy.MatchesSource(document, capture, definition, field));
        Assert.False(FormDocumentCapturePolicy.MatchesSource(document, capture with { VersionId = Guid.CreateVersion7() }, definition, field));
        Assert.False(FormDocumentCapturePolicy.MatchesSource(document, capture with { SourceConversationId = Guid.CreateVersion7() }, definition, field));
        Assert.False(FormDocumentCapturePolicy.MatchesSource(document, capture, definition, Guid.CreateVersion7()));
        var otherKind = internalInbox ? StructuredRecipient.Contact(sender) : StructuredRecipient.Member(sender);
        Assert.False(FormDocumentCapturePolicy.MatchesSource(document, capture with { Respondent = otherKind }, definition, field));
        Assert.True(FormDocumentCapturePolicy.CanConfirm(document, now));
        Assert.False(FormDocumentCapturePolicy.CanConfirm(document, document.ExpiresAtUtc!.Value));
        Assert.True(FormDocumentCapturePolicy.CanConfirm(document, document.ExpiresAtUtc.Value, FormDocumentLimits.Defaults.ProposedExpiryDays + 1));
        Assert.False(FormDocumentCapturePolicy.CanConfirm(document, now.AddDays(1), 1));
    }
}
