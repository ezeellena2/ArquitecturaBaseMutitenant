using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormSuggestionPageRequest : PagedRequest;

public sealed record FormSuggestionFormRow(Guid Id, string Name, FormAudience Audience, bool AppOnly, Guid? ActiveVersionId,
    DateTime? DeactivatedAtUtc, string QuestionsJson)
{
    public int? VersionNumber { get; init; }
    public override string ToString() => nameof(FormSuggestionFormRow);
}

public sealed record FormSuggestionRevisionRow(int Revision, Guid CreatedByUserId, DateTime CreatedAtUtc);

internal sealed record FormSuggestionEditorSnapshot(FormSuggestionSourceResponse Source, IReadOnlyList<FormSuggestionSelectionResponse> Destinations);
