using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormPublishedDocumentRereadTests
{
    private static readonly DateTime ReceivedAtUtc = new(2026, 12, 12, 13, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PublicationCanScheduleItsOriginalEvenWithoutStoredText()
    {
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var source = Source(definitionId);

        Assert.Null(source.Read);
        Assert.True(source.PlanPublishedReread(Guid.NewGuid(), versionId, ReceivedAtUtc, FormDocumentLimits.Defaults).IsFailure);
        var planned = source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc, FormDocumentLimits.Defaults);
        Assert.True(planned.IsSuccess);
        Assert.Equal(planned.Value, source.ExtractionOperationId);
        Assert.True(source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc, FormDocumentLimits.Defaults).IsFailure);
    }

    [Fact]
    public void DeferringForTheQuotaDoesNotRenewRetentionOrClearAnotherOperation()
    {
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var source = Source(definitionId);
        var operation = source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc, FormDocumentLimits.Defaults).Value;
        var expires = source.DeleteAtUtc;

        Assert.False(source.DeferPublishedReread(Guid.NewGuid(), definitionId));
        Assert.True(source.DeferPublishedReread(operation, definitionId));
        Assert.Equal(FormDocumentUnreadReason.RereadLimit, source.UnreadReason);
        Assert.Equal(FormDocumentState.Unclassified, source.State);
        Assert.Equal(expires, source.DeleteAtUtc);
        Assert.Equal(ReceivedAtUtc, source.LastChangedAtUtc);
        Assert.True(source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc.AddDays(1), FormDocumentLimits.Defaults).IsSuccess);
    }

    [Fact]
    public void A_late_page_cannot_restart_an_interrupted_extraction_for_the_same_publication()
    {
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var source = Source(definitionId);
        var operation = source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc, FormDocumentLimits.Defaults).Value;
        source.CancelReclassification(operation);
        Assert.True(source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc.AddMinutes(1), FormDocumentLimits.Defaults).IsFailure);
        Assert.True(source.PlanPublishedReread(definitionId, Guid.NewGuid(), ReceivedAtUtc.AddMinutes(2), FormDocumentLimits.Defaults).IsSuccess);
    }

    [Fact]
    public void AnExpiredOriginalCannotStartEvenIfItStillHasAReference()
    {
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var source = Source(definitionId);
        var limits = FormDocumentLimits.Defaults with { DiscardedRetentionDays = 1 };
        Assert.True(source.PlanPublishedReread(definitionId, versionId, ReceivedAtUtc.AddDays(1), limits).IsFailure);
        Assert.Null(source.ExtractionOperationId);
    }

    private static FormDocument Source(Guid definitionId)
    {
        var document = FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal,
            Guid.NewGuid(), null, ReceivedAtUtc);
        document.FinishUnread(FormDocumentUnreadReason.DailyLimit, ReceivedAtUtc);
        document.SealAuthoringProposal("{}");
        document.BindBuiltDefinition(definitionId);
        return document;
    }
}
