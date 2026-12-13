using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogImportAuthoringPolicy(FormAuthoringGuard guard, IAssistantProposalLookup lookup,
    IStructuredChannelAuthoringImportLookup channel,
    IFormAuthoringOutcomeRepository outcomes, FormCatalogFileResolver resolver)
{
    internal async Task<Result<FormCatalogAuthoringOrigin>> ResolveAsync(FormCatalogImportSource source, Guid catalogId,
        FormCatalogImportMode mode, bool forUpdate, CancellationToken ct)
    {
        if (guard.BusinessActor is not { } actor || !await guard.IsEnabledAsync(ct)) return FormProposalErrors.NotFound;
        var permissions = await guard.ListPermissionsAsync(actor, ct);
        if (!FormAuthoringGuard.CanManage(permissions, StructuredAuthoringKind.Catalog)) return AccessErrors.Wrong;

        if (forUpdate) await outcomes.LockAsync(source.ProposalId, ct);
        var found = forUpdate ? await lookup.LockAsync(source.TurnId, source.ProposalId, ct)
            : await lookup.FindAsync(source.TurnId, source.ProposalId, ct);
        if (found.IsFailure && found.Error.Code == StructuredAuthoringErrors.ProposalNotFoundCode)
            found = await channel.FindAsync(source.TurnId, source.ProposalId, forUpdate, ct);
        if (found.IsFailure) return ProposalError(found.Error);
        var proposal = found.Value;
        if (proposal.RequestedByUserId != actor || proposal.Channel is not (StructuredAuthoringChannel.Home or StructuredAuthoringChannel.WhatsApp)
            || proposal.Kind is not (StructuredAuthoringKind.Catalog or StructuredAuthoringKind.CatalogImport)
            || proposal.Spreadsheet is not { } spreadsheet) return FormProposalErrors.NotFound;

        var receipt = await outcomes.FindAsync(proposal.Id, source.TurnId, actor, ct);
        if (!FormAuthoringGuard.CanUseOwnProposal(await guard.ListPermissionsAsync(actor, ct), proposal.Kind)) return AccessErrors.Wrong;
        if (proposal.Kind == StructuredAuthoringKind.Catalog)
            return receipt is { Kind: FormAuthoringKind.Catalog } && receipt.CreatedId == catalogId
                ? new FormCatalogAuthoringOrigin(proposal, spreadsheet, AlreadyImported: false)
                : FormProposalErrors.NotFound;

        if (proposal.Kind != StructuredAuthoringKind.CatalogImport || proposal.CatalogId != catalogId
            || receipt is not null && (receipt.Kind != FormAuthoringKind.CatalogImport || receipt.CreatedId != catalogId))
            return FormProposalErrors.NotFound;
        if (mode != FormCatalogImportMode.Replace)
            return new ValidationError(new Dictionary<string, string[]> { ["mode"] = [ValidationTexts.FilterInvalid] });

        return new FormCatalogAuthoringOrigin(proposal, spreadsheet, AlreadyImported: receipt is not null);
    }

    internal async Task<Result<(FormCatalogFile File, FormCatalogAuthoringOrigin? Origin)>> ReadInputAsync(
        FormCatalogStoredRow catalog, string? fileName, Stream? content, FormCatalogImportSource? source, FormCatalogImportMode mode,
        IReadOnlyList<FormCatalogField> fields, CancellationToken ct)
    {
        if (source is null)
        {
            var direct = await resolver.ResolveAsync(fileName, content!, catalog.ValueType, fields, ct);
            if (direct.IsFailure) return direct.Error;
            return (direct.Value, null);
        }
        var origin = await ResolveAsync(source, catalog.Id, mode, forUpdate: false, ct);
        if (origin.IsFailure) return origin.Error;
        var opened = origin.Value.Proposal.Channel == StructuredAuthoringChannel.WhatsApp
            ? await channel.ReadSpreadsheetAsync(origin.Value.Spreadsheet, ct)
            : await lookup.ReadSpreadsheetAsync(origin.Value.Spreadsheet, ct);
        if (opened.IsFailure) return ProposalError(opened.Error);
        await using var stream = opened.Value.Content;
        var parsed = await resolver.ResolveAsync(opened.Value.FileName, stream, catalog.ValueType, fields,
            origin.Value.Proposal.SpreadsheetColumns, origin.Value.Proposal.SpreadsheetHasHeaderRow == false, ct);
        if (parsed.IsFailure) return parsed.Error;
        return (parsed.Value, origin.Value);
    }

    internal void RecordApplied(FormCatalogAuthoringOrigin origin, Guid catalogId)
    {
        var proposal = origin.Proposal;
        if (proposal.Kind == StructuredAuthoringKind.CatalogImport)
            outcomes.Add(FormAuthoringOutcome.Record(proposal.Id, proposal.TurnId, proposal.RequestedByUserId,
                FormAuthoringKind.CatalogImport, catalogId, proposal.Channel == StructuredAuthoringChannel.WhatsApp
                    ? FormCatalogProposalChannel.WhatsApp : FormCatalogProposalChannel.Home, proposal.RequestedAtUtc));
    }

    private static Error ProposalError(Error error) => error.Code switch
    {
        StructuredAuthoringErrors.ProposalNotFoundCode or StructuredAuthoringErrors.AttachmentNotFoundCode => FormProposalErrors.NotFound,
        StructuredAuthoringErrors.ProposalUnavailableCode => FormProposalErrors.Replaced,
        _ => error,
    };
}

internal sealed record FormCatalogAuthoringOrigin(StructuredAuthoringProposal Proposal, StructuredAuthoringSpreadsheet Spreadsheet,
    bool AlreadyImported);
