using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormApprovalDocumentTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_passer_follows_the_sealed_self_approval_rule(bool mayDecide)
    {
        var nowUtc = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var respondent = Guid.NewGuid();
        var corrector = Guid.NewGuid();
        var passer = Guid.NewGuid();
        var record = FormRecord.CreateMember(Guid.NewGuid(), Guid.NewGuid(), 1, "document:source", FormRecord.WhatsAppChannel,
            respondent, [], nowUtc, nowUtc);
        var correction = record.CreateCorrection(record.VersionId, "correction:source", "Revisión", corrector, nowUtc);
        var action = FormApprovalTask.Create(record.DefinitionId, correction.Id, Guid.NewGuid(), nowUtc, mayDecide, true, passer);

        Assert.Equal(passer, action.PassedByUserId);
        Assert.Equal(!mayDecide, action.Excludes(respondent, correction));
        Assert.Equal(!mayDecide, action.Excludes(corrector, correction));
        Assert.Equal(!mayDecide, action.Excludes(passer, correction));
        Assert.False(action.Excludes(Guid.NewGuid(), correction));
    }

    [Fact]
    public void Old_and_automatically_passed_records_have_no_additional_exclusion()
    {
        var nowUtc = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var record = FormRecord.CreateContact(Guid.NewGuid(), Guid.NewGuid(), 1, "document:source", FormRecord.WhatsAppChannel,
            Guid.NewGuid(), nowUtc, nowUtc);
        var action = FormApprovalTask.Create(record.DefinitionId, record.Id, Guid.NewGuid(), nowUtc, false, true);

        Assert.Null(action.PassedByUserId);
        Assert.False(action.Excludes(Guid.NewGuid(), record));
    }
}
