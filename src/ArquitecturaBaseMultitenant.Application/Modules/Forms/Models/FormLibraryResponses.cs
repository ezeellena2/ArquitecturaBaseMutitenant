using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormTemplateCategoryLabel(Guid Id, string Name);

public sealed record FormTemplateListItemResponse(Guid Id, string Name, FormTemplateCategoryLabel Category,
    FormTemplateState State, int UsedByCount, DateTime? LastPublishedAtUtc);

public sealed record FormTemplateFilterCountsResponse(int All, int Draft, int Published, int Retired);

public sealed record FormTemplateDetailResponse(Guid Id, FormTemplateState State, FormTemplateCategoryLabel Category,
    FormTemplateDraft Draft, bool HasUnpublishedChanges, FormTemplatePublishedResponse? PublishedVersion,
    FormTemplateRetiredResponse? Retired, int UsedByCount, uint Version)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? LastPublishedAtUtc { get; init; }
}

public sealed record FormTemplatePublishedResponse(int Number, DateTime PublishedAtUtc, string PublishedBy);

public sealed record FormTemplateRetiredResponse(DateTime AtUtc, string By, string Reason);

public sealed record FormTemplateVersionResponse(int Number, DateTime PublishedAtUtc, string PublishedBy, string Reason);

public sealed record FormTemplatePublicationCheckResponse(bool CanPublish, int NextVersionNumber, DateTime DraftSavedAtUtc,
    IReadOnlyList<FormPublicationIssueResponse> Issues, IReadOnlyList<FormTemplateChange> Changes);

public sealed record FormTemplatePublishResponse(int VersionNumber, uint Version);

public enum FormTemplateChangeKind
{
    [JsonStringEnumMemberName("added")] Added,
    [JsonStringEnumMemberName("changed")] Changed,
    [JsonStringEnumMemberName("removed")] Removed,
}

public enum FormTemplateChangeTarget
{
    [JsonStringEnumMemberName("question")] Question,
    [JsonStringEnumMemberName("catalog")] Catalog,
    [JsonStringEnumMemberName("rule")] Rule,
    [JsonStringEnumMemberName("setting")] Setting,
    [JsonStringEnumMemberName("reading")] Reading,
}

public sealed record FormTemplateChange(FormTemplateChangeKind Kind, FormTemplateChangeTarget Target, string Ref, string Label);

public sealed record PlatformFormTemplateCategoryResponse(Guid Id, string Name, int Position, int TemplateCount, uint Version);

public sealed record FormLibraryCategoryResponse(Guid Id, string Name, int Position);

public sealed record FormTemplateUseResponse(Guid Id, string Name, int Count);

public sealed record FormLibraryItemResponse(Guid Id, string Name, string? Description, FormTemplateCategoryLabel Category,
    FormAudience Audience, int QuestionCount, int CatalogCount, FormTemplateUseResponse? UsedIn);

public sealed record FormLibraryDetailResponse(Guid Id, int VersionNumber, string Name, string? Description,
    FormTemplateCategoryLabel Category, FormAudience Audience, string SuggestedPrefix, string SubmitLabel,
    IReadOnlyList<FormTemplateQuestion> Questions, IReadOnlyList<FormDraftTitle> Titles, IReadOnlyList<FormTemplateCatalog> Catalogs,
    IReadOnlyList<FormTemplateRule> Rules, bool HasPdfDesign, FormTemplateUseResponse? UsedIn)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormReadingResponse? Reading { get; init; }
}

public sealed record FormTemplateUseProposalResponse(string Name, string Prefix)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormTemplateSystemFolderResponse? SystemFolder { get; init; }
}
