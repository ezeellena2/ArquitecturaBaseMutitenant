using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormStructuredAuthoring(FormAuthoringGuard guard, IFormAuthoringReader reader,
    IFormAuthoringOutcomeRepository outcomes, FormAuthoringBuilder builder, FormCatalogSpreadsheetAuthoringBuilder spreadsheet,
    FormAuthoringExampleBuilder example) : IStructuredAuthoring
{
    private sealed record AuthoringPage : PagedRequest;

    private const int ToolOutputBytes = 16 * 1024;

    public async Task<Result<StructuredAuthoringSnapshot>> ReadAsync(StructuredAuthoringRead read, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read.Kind is not (StructuredAuthoringKind.Form or StructuredAuthoringKind.Catalog))
            return FormProposalErrors.Invalid("kind");
        if (read.Page is < 1 or > PagedRequest.MaxPage) return FormProposalErrors.Invalid("page");
        if (read.Search?.Length > PagedRequest.MaxSearchLength) return FormProposalErrors.Invalid("search");
        var granted = await AuthorizeAsync(ct);
        if (!FormAuthoringGuard.CanRead(granted, read.Kind)) return FormProposalErrors.NotFound;

        var page = new AuthoringPage { Page = read.Page, Search = read.Search };
        if (read.Kind == StructuredAuthoringKind.Form)
        {
            var forms = await reader.ListFormsAsync(page, ct);
            return Bound(forms.Items.Select(row => new
            {
                row.Id,
                row.Name,
                row.Prefix,
                row.Audience,
                questions = FormDraft.FromJson(row.Draft).Questions.Select(question => new
                {
                    question.FieldId,
                    question.Label,
                    question.Type,
                    question.Required,
                }).ToArray(),
            }), forms.HasNext);
        }

        var catalogs = await reader.ListCatalogsAsync(page, ct);
        return Bound(catalogs.Items.Select(row => new
        {
            row.Id,
            row.Name,
            row.Source,
            row.ValueType,
            fields = FormCatalogField.ListFromJson(row.Fields).Where(field => field.IsActive)
                .Select(field => new { field.Key, field.Name, field.Type }).ToArray(),
        }), catalogs.HasNext);
    }

    public async Task<Result<StructuredAuthoringSpreadsheetSample>> ReadSpreadsheetAsync(string fileName, Stream content, CancellationToken ct)
    {
        var granted = await AuthorizeAsync(ct);
        if (!FormAuthoringGuard.CanManage(granted, StructuredAuthoringKind.Catalog)
            && !FormAuthoringGuard.CanManage(granted, StructuredAuthoringKind.Form)) return FormProposalErrors.NotFound;
        return await spreadsheet.ReadAsync(fileName, content, ct);
    }

    public async Task<Result<StructuredAuthoringDraft>> ProposeAsync(StructuredAuthoringRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var granted = await AuthorizeAsync(ct);
        if (!FormAuthoringGuard.CanUseOwnProposal(granted, request.Kind)) return FormProposalErrors.NotFound;
        return request.Kind switch
        {
            StructuredAuthoringKind.Form => await BuildFormAsync(request, granted, ct),
            StructuredAuthoringKind.Catalog => await builder.BuildCatalogAsync(request, ct),
            StructuredAuthoringKind.CatalogImport => await spreadsheet.BuildImportAsync(request, ct),
            _ => FormProposalErrors.Invalid("kind"),
        };
    }

    private async Task<Result<StructuredAuthoringDraft>> BuildFormAsync(StructuredAuthoringRequest request,
        IReadOnlyList<string> granted, CancellationToken ct)
    {
        var draft = await builder.BuildFormAsync(request, ct);
        if (draft.IsFailure || request.Example is not { } offer) return draft;
        return await example.EnrichAsync(draft.Value, request.Arguments, offer, CanReadTemplates(granted), ct);
    }

    public async Task<Result<StructuredAuthoringPreparedExample>> PrepareExampleAsync(string mediaType, Stream content, bool includeTemplates,
        CancellationToken ct)
    {
        var granted = await AuthorizeAsync(ct);
        if (!FormAuthoringGuard.CanManage(granted, StructuredAuthoringKind.Form)) return FormProposalErrors.NotFound;
        return await example.PrepareAsync(mediaType, content, includeTemplates && CanReadTemplates(granted), ct);
    }

    private static bool CanReadTemplates(IReadOnlyList<string> granted) => granted.Contains(Permissions.Forms.Read, StringComparer.Ordinal);

    public async Task<Result> CheckDeclineAsync(StructuredAuthoringDecline decline, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(decline);
        if (decline.Kind is not (StructuredAuthoringKind.Form or StructuredAuthoringKind.Catalog))
            return FormProposalErrors.Invalid("kind");
        var granted = await AuthorizeAsync(ct);
        if (decline.Reason == StructuredAuthoringDeclineReason.Permission)
            return decline.ExistingId is null && !FormAuthoringGuard.CanManage(granted, decline.Kind)
                ? Result.Success() : FormProposalErrors.Invalid("reason");
        if (decline.Reason != StructuredAuthoringDeclineReason.Existing || decline.ExistingId is not { } id
            || !FormAuthoringGuard.CanRead(granted, decline.Kind)) return FormProposalErrors.Invalid("reason");
        return await reader.ExistsAsync(StoredKind(decline.Kind), id, ct) ? Result.Success() : FormProposalErrors.Invalid("existingId");
    }

    public async Task<IReadOnlyList<StructuredAuthoringAvailability>> InspectAsync(
        IReadOnlyCollection<StructuredAuthoringStateCheck> proposals, CancellationToken ct)
    {
        if (proposals.Count == 0) return [];
        if (!await guard.IsEnabledAsync(ct))
            return [.. proposals.Select(row => new StructuredAuthoringAvailability(row.ProposalId, Unavailable: StructuredAuthoringUnavailable.Module))];
        if (guard.BusinessActor is not { } actor)
            return [.. proposals.Select(row => new StructuredAuthoringAvailability(row.ProposalId, Unavailable: StructuredAuthoringUnavailable.Permission))];

        var granted = await guard.ListPermissionsAsync(actor, ct);
        var authorized = proposals.Where(row => FormAuthoringGuard.CanUseOwnProposal(granted, row.Kind))
            .Select(row => row.ProposalId).ToHashSet();
        var receipt = (await outcomes.ListAsync(actor, authorized, ct)).ToDictionary(row => row.ProposalId, row => row.CreatedId);
        var targets = await reader.ListExistingCatalogIdsAsync([.. proposals
            .Where(row => row.Kind == StructuredAuthoringKind.CatalogImport && authorized.Contains(row.ProposalId))
            .Select(row => row.CatalogId).OfType<Guid>().Distinct()], ct);
        var canReadCatalogNames = granted.Contains(Permissions.Forms.CatalogsRead, StringComparer.Ordinal);
        var canReadTemplates = CanReadTemplates(granted);
        return [.. proposals.Select(row => AvailabilityOf(row, authorized, receipt, targets) with
        {
            CanReadCatalogNames = canReadCatalogNames,
            CanReadTemplates = canReadTemplates,
        })];
    }

    private static StructuredAuthoringAvailability AvailabilityOf(StructuredAuthoringStateCheck proposal, HashSet<Guid> authorized,
        Dictionary<Guid, Guid> receipt, IReadOnlyList<Guid> targets)
    {
        if (!authorized.Contains(proposal.ProposalId))
            return new(proposal.ProposalId, Unavailable: StructuredAuthoringUnavailable.Permission);
        if (receipt.TryGetValue(proposal.ProposalId, out var created)) return new(proposal.ProposalId, created);
        if (proposal.Kind == StructuredAuthoringKind.CatalogImport
            && (proposal.CatalogId is not { } target || !targets.Contains(target)))
            return new(proposal.ProposalId, Unavailable: StructuredAuthoringUnavailable.Target);
        return new(proposal.ProposalId);
    }

    public JsonElement? ProjectFormPreview(JsonElement content, IReadOnlyDictionary<Guid, string>? catalogNames,
        JsonElement? examplePreview, bool canReadTemplates) =>
        FormAuthoringPublicPreview.Project(content, catalogNames, examplePreview, canReadTemplates);

    public IReadOnlyList<Guid> ChangedFormQuestionIds(StructuredAuthoringDraft previous, StructuredAuthoringDraft current) =>
        FormAuthoringQuestionChanges.Find(previous.Content, current.Content, current.Draft);

    public async Task<Result<IReadOnlyList<StructuredAuthoringOutcome>>> GetOutcomesAsync(
        IReadOnlyCollection<Guid> proposalIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(proposalIds);
        if (proposalIds.Count == 0 || guard.BusinessActor is not { } actor) return Result.Success<IReadOnlyList<StructuredAuthoringOutcome>>([]);
        var granted = await AuthorizeAsync(ct);
        var found = await outcomes.ListAsync(actor, proposalIds, ct);
        return Result.Success<IReadOnlyList<StructuredAuthoringOutcome>>([.. found.Select(row =>
            new StructuredAuthoringOutcome(row.ProposalId, row.CreatedId, PublicKind(row.Kind)))
            .Where(row => FormAuthoringGuard.CanUseOwnProposal(granted, row.Kind))]);
    }

    private async Task<IReadOnlyList<string>> AuthorizeAsync(CancellationToken ct) =>
        guard.BusinessActor is { } actor && await guard.IsEnabledAsync(ct) ? await guard.ListPermissionsAsync(actor, ct) : [];

    private static StructuredAuthoringSnapshot Bound<T>(IEnumerable<T> source, bool hasMore)
    {
        var items = new List<T>();
        foreach (var item in source)
        {
            items.Add(item);
            var snapshot = new StructuredAuthoringSnapshot(FormAuthoringJson.Write(items), hasMore);
            if (Encoding.UTF8.GetByteCount(FormAuthoringJson.Write(snapshot).GetRawText()) <= ToolOutputBytes) continue;
            items.RemoveAt(items.Count - 1);
            return new StructuredAuthoringSnapshot(FormAuthoringJson.Write(items), HasMore: true);
        }
        return new StructuredAuthoringSnapshot(FormAuthoringJson.Write(items), hasMore);
    }

    private static FormAuthoringKind StoredKind(StructuredAuthoringKind kind) =>
        kind == StructuredAuthoringKind.Form ? FormAuthoringKind.Form : FormAuthoringKind.Catalog;

    private static StructuredAuthoringKind PublicKind(FormAuthoringKind kind) => kind switch
    {
        FormAuthoringKind.Form => StructuredAuthoringKind.Form,
        FormAuthoringKind.Catalog => StructuredAuthoringKind.Catalog,
        FormAuthoringKind.CatalogImport => StructuredAuthoringKind.CatalogImport,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
