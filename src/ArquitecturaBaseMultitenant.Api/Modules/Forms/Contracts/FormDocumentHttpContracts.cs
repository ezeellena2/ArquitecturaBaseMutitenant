using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormDocumentFiltersHttpRequest(Guid? Form, IReadOnlyList<FormRecordRespondentFilterHttpInput>? Senders,
    FormRecordReceivedFilterHttpInput? Received, IReadOnlyList<FormDocumentState>? States, IReadOnlyList<string>? Companies,
    string? Search, int? Page, int? PageSize, string? Sort)
{
    public override string ToString() => nameof(FormDocumentFiltersHttpRequest);
}

public sealed record SaveFormDocumentHttpRequest(IReadOnlyDictionary<Guid, JsonElement>? Values, uint Version)
{
    public override string ToString() => nameof(SaveFormDocumentHttpRequest);
}

public sealed record ReadFormDocumentHttpRequest(Guid FormId, uint Version);

public sealed record ChangeFormDocumentHttpRequest(uint Version);

public sealed record RecordFormDocumentHttpRequest(uint Version, bool? ConfirmRepeated);

public sealed record RecordFormDocumentMultipartHttpRequest(uint Version, bool? ConfirmRepeated, string? Answers)
{
    public override string ToString() => nameof(RecordFormDocumentMultipartHttpRequest);
}

public sealed record CreateFormDocumentDraftHttpRequest(Guid? ProposalId, Guid? TemplateId, string? Name, string? Prefix);

public sealed record CreateFormFromAssistantHttpRequest(Guid TurnId, Guid ProposalId);

public sealed record FormReadingExamplesHttpQuery(int? Page, int? PageSize);

public sealed record ApproveProposedCatalogHttpRequest(uint Version);
