using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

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
    FormReadingCatalogMatch? CatalogMatch)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormFixedValidation>? LockedValidations { get; init; }
}

public sealed record FormReadingResponse(string Recognition, bool WrittenByAi,
    IReadOnlyList<FormReadingFieldResponse> Fields, IReadOnlyList<Guid> DuplicateFieldIds, Guid? AttachmentFieldId)
{
    internal static FormReadingResponse? Of(FormReading? reading) => reading is null ? null : new(reading.Recognition, reading.WrittenByAi,
        [.. reading.Fields.Select(field => new FormReadingFieldResponse(field.FieldId, field.Data, field.Validations,
            field.CatalogMatch is { } match ? new FormReadingCatalogMatch(match.CatalogId, match.CatalogFieldId) : null)
            { LockedValidations = field.LockedValidations })], reading.DuplicateFieldIds, reading.AttachmentFieldId);

    internal FormReading ToReading() => new(Recognition, WrittenByAi,
        [.. (Fields ?? []).Select(field => field is null ? null! : new FormReadingField(field.FieldId, field.Data, field.Validations,
            field.CatalogMatch is { } match ? new FormReadingCatalog(match.CatalogId, match.CatalogFieldId) : null))],
        DuplicateFieldIds ?? [], AttachmentFieldId);

    public override string ToString() => nameof(FormReadingResponse);
}

public sealed record FormAuthoringFormContent(string Name, string Prefix, string SubmitLabel, FormAudience Audience,
    IReadOnlyList<FormQuestionResponse> Questions, IReadOnlyList<FormSectionTitleResponse> Titles, FormReadingResponse? Reading,
    IReadOnlyList<FormDocumentFieldResponse>? Samples)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FormDocumentSimilarTemplateResponse? SimilarTemplate { get; init; }

    public override string ToString() => nameof(FormAuthoringFormContent);
}

public sealed record FormDocumentSimilarTemplateResponse(Guid Id, string Name, int VersionNumber);

public sealed record FormDocumentBuildProposalResponse(Guid ProposalId, FormAuthoringFormContent Content,
    FormDocumentSimilarTemplateResponse? SimilarTemplate);
