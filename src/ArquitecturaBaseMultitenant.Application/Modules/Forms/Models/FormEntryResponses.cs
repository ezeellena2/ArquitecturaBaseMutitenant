using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormEntryListItemResponse(Guid Id, string Name, DateTime? DeactivatedAtUtc, bool CanLoad,
    int OwnCount, FormEntryLastOwnResponse? LastOwn)
{
    public IReadOnlyList<FormFolderBadge> Folders { get; init; } = [];
    public int FolderCount { get; init; }
}

public sealed record FormEntryLastOwnResponse(Guid Id, string DisplayNumber, DateTime SubmittedAtUtc);

public sealed record FormEntryResponse(Guid VersionId, int VersionNumber, string Name, string SubmitLabel, long MaxFileBytes,
    IReadOnlyList<FormEntryQuestionResponse> Questions, IReadOnlyList<FormSectionTitleResponse> Titles);

public sealed record FormEntryQuestionResponse(Guid FieldId, FormQuestionType Type, string Label, string? Help, bool Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentationDetail? Presentation, FormPhotoSource? PhotoSource, int? MinFiles, int? MaxFiles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FormLogicConditionInput>? VisibleIf,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FormCalculationInput? Calculation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FormRowsInput? Rows,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RowsOf)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormChoiceResponse>? Choices { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormEntryQuestionOptionsResponse? Options { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? DependsOnFieldId { get; init; }
}

public sealed record FormEntryQuestionOptionsResponse(int Total,
    [property: JsonPropertyName("single")] FormEntryOptionResponse? SingleOption, string? MissingData);

public sealed record FormEntryOptionResponse(Guid Id, string Text, string? Detail, IReadOnlyDictionary<Guid, string?>? Fields);

public sealed record FormEntrySubmittedResponse(Guid RecordId, string DisplayNumber, DateTime SubmittedAtUtc,
    IReadOnlyList<FormEntryCalculationResponse> Calculations);

public sealed record FormEntryCalculationResponse(Guid FieldId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] FormRecordValueResponse? Value)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RowIndex { get; init; }
}

public sealed record FormAppPublicationResponse(Guid PublicationId, FormPublicationState State);
