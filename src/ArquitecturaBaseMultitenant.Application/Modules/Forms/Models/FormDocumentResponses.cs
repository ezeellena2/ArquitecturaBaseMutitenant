using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public enum FormDocumentState { Received, Proposed, Unclassified, Confirmed, AutoLoaded, Discarded }

public enum FormDocumentUnreadReason { Protected, DailyLimit, TooManyPages, RereadLimit, Unreadable }

public enum FormDocumentDiscardReason { Manual, Expired }

public enum FormDocumentFieldState { Read, Review, Unread, Invalid }

public sealed record FormReadingTemplateResponse(Guid Id, int Version, string? Name);

public sealed record FormDocumentSenderOptionResponse(Guid Id, FormRespondentKind Kind, string Label)
{
    public override string ToString() => nameof(FormDocumentSenderOptionResponse);
}

public sealed record FormDocumentReferenceResponse(Guid Id, string Name);

public sealed record FormDocumentRecordResponse(Guid DefinitionId, Guid Id, string DisplayNumber, DateTime SubmittedAtUtc);

public sealed record FormDocumentRowResponse(Guid Id, string FileName, string MediaType, string? FormName,
    FormRecordRespondentResponse Sender, DateTime ReceivedAtUtc, FormDocumentState State, string? Summary,
    FormDocumentRecordResponse? Record, DateTime? DeleteAtUtc, DateTime? ExpiresAtUtc, FormRecordCompanyResponse? Company,
    FormDocumentUnreadReason? UnreadReason, FormDocumentDiscardReason? DiscardReason, int? ReasonLimit,
    bool CanReview, uint Version)
{
    public override string ToString() => nameof(FormDocumentRowResponse);
}

public sealed record FormDocumentFieldResponse(Guid FieldId, string Label, FormDocumentFieldState State,
    FormRecordValueResponse? Proposed, FormRecordValueResponse? Current, IReadOnlyList<string> ValidationCodes)
{
    public override string ToString() => nameof(FormDocumentFieldResponse);
}

public sealed record FormDocumentDetailResponse(FormDocumentRowResponse Document, Guid? DefinitionId, Guid? VersionId,
    string? Why, IReadOnlyList<FormDocumentFieldResponse> Fields, FormDocumentRecordResponse? DuplicateOf,
    IReadOnlyList<FormDocumentReferenceResponse> CandidateForms, FormEntryResponse? Entry,
    bool IsReading, bool RequiresEntry, Guid? AttachmentFieldId = null, long? AttachmentBytes = null)
{
    public override string ToString() => nameof(FormDocumentDetailResponse);
}

public sealed record FormDocumentStateCountResponse(FormDocumentState State, int Count);

public sealed record FormDocumentFacetCountResponse(Guid? Id, string? Label, int Count);

public sealed record FormDocumentFacetsResponse(int Total, IReadOnlyList<FormDocumentStateCountResponse> States,
    IReadOnlyList<FormDocumentFacetCountResponse> Forms, IReadOnlyList<FormDocumentFacetCountResponse> Companies);

public sealed record FormDocumentRecordedResponse(Guid RecordId, string DisplayNumber, uint Version);

public sealed record FormReadingStatsResponse(int ConfirmedRun, IReadOnlyList<FormReadingPrecisionResponse> Precision);

public sealed record FormReadingPrecisionResponse(Guid FieldId, string Label, int Read, int Confirmed, int Corrected);

public sealed record FormReadingExampleResponse(Guid DocumentId, Guid FieldId, FormRecordValueResponse? Proposed,
    FormRecordValueResponse? Confirmed, string? CorrectedBy, DateTime CorrectedAtUtc)
{
    public override string ToString() => nameof(FormReadingExampleResponse);
}

public sealed record FormReadingCatalogMatch(Guid CatalogId, Guid? CatalogFieldId);

public sealed record FormReadingFieldResponse(Guid FieldId, string Data, IReadOnlyList<FormFixedValidation> Validations,
    FormReadingCatalogMatch? CatalogMatch);

public sealed record FormReadingResponse(string Recognition, bool WrittenByAi,
    IReadOnlyList<FormReadingFieldResponse> Fields, IReadOnlyList<Guid> DuplicateFieldIds, Guid? AttachmentFieldId)
{
    public override string ToString() => nameof(FormReadingResponse);
}

public sealed record FormAuthoringFormContent(string Name, string Prefix, string SubmitLabel, FormAudience Audience,
    IReadOnlyList<FormQuestionResponse> Questions, IReadOnlyList<FormSectionTitleResponse> Titles, FormReadingResponse? Reading,
    IReadOnlyList<FormDocumentFieldResponse>? Samples)
{
    public override string ToString() => nameof(FormAuthoringFormContent);
}

public sealed record FormDocumentSimilarTemplateResponse(Guid Id, string Name, int VersionNumber);

public sealed record FormDocumentBuildProposalResponse(Guid ProposalId, FormAuthoringFormContent Content,
    FormDocumentSimilarTemplateResponse? SimilarTemplate);
