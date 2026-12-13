using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormDocumentStateTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_retry_cannot_reserve_a_second_quota_or_change_the_sealed_version()
    {
        var document = Receive();
        var candidate = Guid.NewGuid();
        var version = Guid.NewGuid();
        Assert.True(document.BeginRead("[]", Now));
        Assert.False(document.BeginRead("[{}]", Now.AddSeconds(2)));
        Assert.Equal("[]", document.ReadQuotaKeysJson);
        Assert.True(document.MarkReadProviderAttempt(Now.AddSeconds(3)));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [candidate], null, Now.AddSeconds(5)));
        Assert.Null(document.ReadQuotaKeysJson);
        Assert.False(document.FinishClassified(new string('b', 64), "{}", [], null, Now.AddSeconds(6)));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(candidate, version, Now.AddSeconds(7)));
        Assert.Null(document.ChooseReadCandidate(candidate, Guid.NewGuid(), Now.AddSeconds(8)));
        Assert.False(document.FinishExtracted(Guid.NewGuid(), "[]", Now.AddSeconds(8)));
        Assert.Equal(version, document.VersionId);
        Assert.True(document.FinishExtracted(operation, "[]", Now.AddSeconds(9)));
        Assert.Equal(FormDocumentState.Proposed, document.State);
        Assert.Null(document.DeleteAtUtc);
        Assert.Equal(Now.AddSeconds(9).AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays), document.ExpiresAtUtc);
    }

    [Fact]
    public void Ambiguous_read_waits_with_retention_until_one_sealed_option_is_consumed()
    {
        var document = Receive();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var version = Guid.NewGuid();
        var limits = FormDocumentLimits.Defaults;
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [first, second], null, Now,
            offeredChoices: [first, second]));
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.NotNull(document.DeleteAtUtc);
        Assert.Null(document.ExtractionOperationId);
        Assert.Null(document.ChooseReadingOption(Guid.NewGuid(), version, Now, limits));
        Assert.Null(document.ChooseReadingOption(first, version, Now.AddDays(limits.DiscardedRetentionDays), limits));

        var operation = Assert.IsType<Guid>(document.ChooseReadingOption(second, version, Now.AddMinutes(1), limits));
        Assert.Equal(FormDocumentState.Received, document.State);
        Assert.Null(document.DeleteAtUtc);
        Assert.Null(document.CandidateDefinitionIds);
        Assert.Null(document.ChooseReadingOption(first, version, Now.AddMinutes(2), limits));
        Assert.Equal(operation, document.ExtractionOperationId);
        Assert.Equal(second, document.DefinitionId);
        Assert.Equal(version, document.VersionId);
    }

    [Fact]
    public void Declining_unrecognized_document_keeps_the_original_and_closes_the_choice_once()
    {
        var document = Receive();
        var file = document.FileId;
        var candidate = Guid.NewGuid();
        var limits = FormDocumentLimits.Defaults;
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [], null, Now, offeredChoices: [candidate]));
        Assert.True(document.DeclineReadingOptions(Now.AddMinutes(1), limits));
        Assert.False(document.DeclineReadingOptions(Now.AddMinutes(2), limits));
        Assert.Null(document.ChooseReadingOption(candidate, Guid.NewGuid(), Now.AddMinutes(2), limits));
        Assert.Equal(file, document.FileId);
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.NotNull(document.Read);
    }

    [Fact]
    public void A_duplicate_is_kept_for_review_and_never_seals_a_new_offer()
    {
        var document = Receive();
        var candidate = Guid.NewGuid();
        var duplicate = Guid.NewGuid();
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [candidate], duplicate, Now.AddSeconds(5)));
        Assert.Equal(duplicate, document.DuplicateOfId);
        Assert.Null(document.ChooseReadCandidate(candidate, Guid.NewGuid(), Now.AddSeconds(6)));
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.Equal(Now.AddSeconds(5).AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays), document.DeleteAtUtc);
    }

    [Fact]
    public void An_unread_document_has_the_baseline_retention_date()
    {
        var document = Receive();
        var unreadAt = Now.AddMinutes(1);
        document.FinishUnread(FormDocumentUnreadReason.TooManyPages, unreadAt, 24);
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.Equal(unreadAt.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays), document.DeleteAtUtc);
        Assert.Null(document.ExpiresAtUtc);
        Assert.Equal(24, document.PageCount);
    }

    [Fact]
    public void A_spreadsheet_keeps_source_rows_and_its_duplicate_points_to_the_first_row()
    {
        var document = Receive();
        var form = Guid.NewGuid();
        var version = Guid.NewGuid();
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [form], null, Now));
        var first = document.AddSpreadsheetRow(2, form, version, "{}", "[]", null, Now);
        var repeated = document.AddSpreadsheetRow(3, form, version, "{}", "[]", first.Id, Now);
        document.CompleteSpreadsheet(Now);
        Assert.True(document.IsSpreadsheetContainer);
        Assert.Equal(2, first.SourceRow);
        Assert.Equal(3, repeated.SourceRow);
        Assert.Equal(document.FileId, repeated.FileId);
        Assert.Equal(document.Sha256, repeated.Sha256);
        Assert.Equal(first.Id, repeated.DuplicateOfId);
        Assert.Equal(FormDocumentState.Proposed, first.State);
        Assert.Equal(FormDocumentState.Unclassified, repeated.State);
    }

    [Fact]
    public void The_same_operation_from_a_different_file_cannot_finish_as_a_proposal()
    {
        var document = Receive();
        var form = Guid.NewGuid();
        var duplicate = Guid.NewGuid();
        var signature = new string('b', 64);
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [form], null, Now));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(form, Guid.NewGuid(), Now));

        Assert.True(document.FinishExtracted(operation, "[]", Now, signature, duplicate));
        Assert.Equal(duplicate, document.DuplicateOfId);
        Assert.Equal(signature, document.DuplicateSignature);
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        Assert.Null(document.ExpiresAtUtc);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Only_unclassified_documents_without_duplicates_keep_a_comparable_topic(bool recognized, bool repeated, bool expected)
    {
        var document = Receive();
        var topic = new string('c', 64);
        Assert.True(document.BeginRead("[]", Now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", recognized ? [Guid.NewGuid()] : [], repeated ? Guid.NewGuid() : null,
            Now, similarityKey: topic));
        Assert.Equal(expected ? topic : null, document.SimilarityKey);

        document.ForgetSender();
        Assert.Null(document.SimilarityKey);
    }

    private static FormDocument Receive() => FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Customers,
        null, Guid.NewGuid(), Now);
}
