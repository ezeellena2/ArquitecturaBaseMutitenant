using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Busca y cuenta documentos por formulario. Usá form para uno o forms para hasta 100, sin combinarlos.</summary>
public sealed record FormDocumentFiltersHttpRequest(Guid? Form, IReadOnlyList<FormRecordRespondentFilterHttpInput>? Senders,
    FormRecordReceivedFilterHttpInput? Received, IReadOnlyList<FormDocumentState>? States, IReadOnlyList<string>? Companies,
    string? Search, int? Page, int? PageSize, string? Sort, FormRespondentKind? SenderKind = null,
    IReadOnlyList<Guid>? Forms = null)
{
    internal FormDocumentSearchRequest ToApplication() => new()
    {
        Form = Form,
        Forms = Forms,
        SenderKind = SenderKind,
        Senders = Senders is null ? [] : [.. Senders.Select(sender =>
            sender is null ? null : new FormRecordRespondentInput(sender.Kind, sender.Id))],
        Received = Received is null ? null : new FormRecordReceivedInput(Received.Preset, Received.FromUtc, Received.ToUtc),
        States = States ?? [],
        Companies = Companies ?? [],
        Search = Search,
        Page = Page ?? PagedRequest.DefaultPage,
        PageSize = PageSize ?? PagedRequest.DefaultPageSize,
        Sort = Sort,
    };

    public override string ToString() => nameof(FormDocumentFiltersHttpRequest);
}

public sealed record SaveFormDocumentHttpRequest(IReadOnlyDictionary<Guid, JsonElement>? Values, uint Version)
{
    public override string ToString() => nameof(SaveFormDocumentHttpRequest);
}

public sealed record ReadFormDocumentHttpRequest(Guid FormId, uint Version);

public sealed record ChangeFormDocumentHttpRequest(uint Version);

public sealed record RecordFormDocumentHttpRequest([property: System.Text.Json.Serialization.JsonRequired] uint Version, bool? ConfirmRepeated);

public sealed record RecordFormDocumentMultipartHttpRequest(uint Version, bool? ConfirmRepeated, string? Answers)
{
    public override string ToString() => nameof(RecordFormDocumentMultipartHttpRequest);
}

public sealed record CreateFormDocumentDraftHttpRequest(Guid? ProposalId, Guid? TemplateId, string? Name, string? Prefix, Guid? FolderId = null);

public sealed record CreateFormFromAssistantHttpRequest(Guid TurnId, Guid ProposalId);

public sealed record FormReadingExamplesHttpQuery(int? Page, int? PageSize);
