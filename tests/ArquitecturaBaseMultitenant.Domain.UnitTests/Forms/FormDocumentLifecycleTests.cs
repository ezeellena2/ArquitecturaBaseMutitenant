using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormDocumentLifecycleTests
{
    private static readonly DateTime First = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Reopening_an_unclassified_document_restores_the_state_and_restarts_retention()
    {
        var document = Receive();
        document.FinishUnread(FormDocumentUnreadReason.Unreadable, First);
        Assert.True(document.Discard(First.AddDays(2)).IsSuccess);

        var reopenedAt = First.AddDays(3);
        Assert.True(document.Reopen(reopenedAt).IsSuccess);
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.Null(document.DiscardReason);
        Assert.Null(document.StateBeforeDiscard);
        Assert.Equal(reopenedAt.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays), document.DeleteAtUtc);
        Assert.Equal(FormDocumentErrors.NotDiscarded.Code, document.Reopen(reopenedAt).Error.Code);
    }

    [Fact]
    public void Reopening_a_proposal_does_not_repeat_the_document_read()
    {
        var document = Receive();
        var definition = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        Assert.True(document.BeginRead("[]", First));
        Assert.True(document.FinishClassified(new string('a', TextLimits.FileSha256), "{}", [definition], null, First.AddSeconds(1)));
        var extraction = document.ChooseReadCandidate(definition, version, First.AddSeconds(2));
        Assert.NotNull(extraction);
        Assert.True(document.FinishExtracted(extraction.Value, "[]", First.AddSeconds(3)));
        Assert.True(document.Discard(First.AddMinutes(1)).IsSuccess);

        var reopenedAt = First.AddDays(2);
        Assert.True(document.Reopen(reopenedAt).IsSuccess);
        Assert.Equal(FormDocumentState.Proposed, document.State);
        Assert.Equal(version, document.VersionId);
        Assert.Equal("[]", document.Proposed);
        Assert.Null(document.DeleteAtUtc);
        Assert.Equal(reopenedAt.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays), document.ExpiresAtUtc);
    }

    private static FormDocument Receive() => FormDocument.Receive(Guid.CreateVersion7(), Guid.CreateVersion7(),
        Guid.CreateVersion7(), FormDocumentInbox.Internal, Guid.CreateVersion7(), null, First);
}
