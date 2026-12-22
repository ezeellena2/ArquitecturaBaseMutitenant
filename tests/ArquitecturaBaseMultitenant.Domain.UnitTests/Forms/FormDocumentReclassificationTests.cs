using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormDocumentReclassificationTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 16, 0, 0, DateTimeKind.Utc);
    private static readonly FormDocumentLimits Limits = FormDocumentLimits.Defaults;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reopening_cancels_the_previous_extraction(bool afterCleanup)
    {
        var document = Proposed();
        var operation = document.PlanReclassification(Now.AddMinutes(1), Limits).Value;
        var expiry = document.ExpiresAtUtc!.Value;
        if (afterCleanup) Assert.True(document.Expire(expiry, expiry, Limits.ProposedExpiryDays));

        Assert.True(document.Reopen(expiry.AddMinutes(1), Limits).IsSuccess);
        Assert.False(document.CompleteReclassification(operation, Guid.NewGuid(), Guid.NewGuid(), "obsolete",
            expiry.AddMinutes(2), Limits, null, null, null));
        Assert.Null(document.ExtractionOperationId);
        Assert.Equal("first proposal", document.Proposed);
    }

    [Fact]
    public void A_new_form_reuses_the_original_read_and_replaces_the_proposal_only_after_extraction()
    {
        var document = Proposed();
        var originalId = document.DefinitionId;
        var operation = document.PlanReclassification(Now.AddMinutes(1), Limits);
        Assert.True(operation.IsSuccess);
        Assert.Equal(FormDocumentState.Proposed, document.State);
        Assert.Equal(originalId, document.DefinitionId);
        Assert.Equal("first proposal", document.Proposed);
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, document.PlanReclassification(Now.AddMinutes(2), Limits).Error.Code);

        var target = Guid.NewGuid();
        var activeVersion = Guid.NewGuid();
        Assert.True(document.CompleteReclassification(operation.Value, target, activeVersion, "new proposal",
            Now.AddMinutes(3), Limits, null, null, "new terms"));
        Assert.Equal(target, document.DefinitionId);
        Assert.Equal(activeVersion, document.VersionId);
        Assert.Equal("new proposal", document.Proposed);
        Assert.Equal("sealed read", document.Read);
        Assert.Null(document.ExtractionOperationId);
    }

    [Fact]
    public void An_expired_or_cancelled_attempt_cannot_replace_the_existing_proposal()
    {
        var document = Proposed();
        var expiresAt = Now.AddDays(Limits.ProposedExpiryDays);
        Assert.Equal(FormDocumentErrors.AlreadyResolved.Code, document.PlanReclassification(expiresAt, Limits).Error.Code);

        var operation = document.PlanReclassification(Now.AddMinutes(1), Limits).Value;
        document.CancelReclassification(operation);
        var retry = document.PlanReclassification(Now.AddMinutes(2), Limits).Value;
        Assert.False(document.CompleteReclassification(operation, Guid.NewGuid(), Guid.NewGuid(), "obsolete",
            Now.AddMinutes(3), Limits, null, null, null));
        Assert.Equal(retry, document.ExtractionOperationId);
        Assert.False(document.CompleteReclassification(retry, Guid.NewGuid(), Guid.NewGuid(), "expired",
            expiresAt, Limits, null, null, null));
        Assert.Equal("first proposal", document.Proposed);
        Assert.Null(document.ExtractionOperationId);
    }

    private static FormDocument Proposed()
    {
        var document = FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Customers,
            null, Guid.NewGuid(), Now);
        var form = Guid.NewGuid();
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "sealed read", [form], null, Now));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(form, Guid.NewGuid(), Now));
        Assert.True(document.FinishExtracted(operation, "first proposal", Now));
        return document;
    }
}
