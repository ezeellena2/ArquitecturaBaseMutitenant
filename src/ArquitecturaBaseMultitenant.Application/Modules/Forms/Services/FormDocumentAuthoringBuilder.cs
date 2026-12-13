using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormDocumentAuthoringProposal(StructuredAuthoringProposal Proposal, FormDocumentBuildProposalResponse Preview, DateTime SourceChangedAtUtc)
{
    public override string ToString() => nameof(FormDocumentAuthoringProposal);
}

internal sealed class FormDocumentAuthoringBuilder(FormDocumentContentResolver content, FormSettingsResolver settings,
    FormDocumentAuthoringLibraryResolver templates, IStructuredDocumentAuthor author, FormAuthoringBuilder drafts,
    FormDocumentAuthoringPolicy policy, TimeProvider clock)
{
    internal async Task<Result<FormDocumentAuthoringProposal>> BuildAsync(FormDocument document, Guid owner, CancellationToken ct)
    {
        var maxPdfPages = (await settings.EffectiveDocumentLimitsAsync(ct)).PdfPages;
        var read = FormDocumentReadingWriter.ReadClassification(document.Read)?.ReadText;
        await using var original = string.IsNullOrWhiteSpace(read)
            ? await content.ReadAsync(document.Id, document.FileId, maxPdfPages, ct) : null;
        var source = !string.IsNullOrWhiteSpace(read) ? new StructuredDocumentText(read) : original?.Model;
        if (source is null && original?.Sheet is { } sheet)
        {
            var sample = FormCatalogSpreadsheetAuthoringBuilder.BuildSample(sheet);
            if (sample.IsFailure) return FormDocumentErrors.ReadingUnavailable;
            source = new StructuredDocumentTable(sample.Value.Headers, [.. sample.Value.Rows.Select((cells, index) =>
                new StructuredDocumentTableRow(index + 1, cells))]);
        }
        if (source is null) return FormDocumentErrors.ReadingUnavailable;

        var choices = await policy.CanSeeTemplatesAsync(owner, ct) ? await templates.ListAsync(ct) : [];
        var proposed = await author.ProposeAsync(new(source, choices, async token =>
            await policy.IsCurrentAsync(document, owner, token) && (choices.Count == 0 || await policy.CanSeeTemplatesAsync(owner, token))), ct);
        if (proposed.IsFailure) return proposed.Error.Code switch
        {
            StructuredAuthoringErrors.LimitMonthlyReachedCode or StructuredAuthoringErrors.LimitDailyReachedCode => FormDocumentErrors.BudgetExhausted,
            StructuredAuthoringErrors.TurnNotFoundCode => FormDocumentErrors.NotFound,
            _ => proposed.Error,
        };
        var permitted = await policy.AuthorizeAsync(document, ct);
        if (permitted.IsFailure) return permitted.Error;
        if (permitted.Value != owner) return FormDocumentErrors.NotFound;
        var result = proposed.Value;
        var draft = await drafts.BuildFormAsync(new(StructuredAuthoringKind.Form, result.Form), ct);
        if (draft.IsFailure) return draft.Error;
        var validated = FormAuthoringJson.Read<FormAuthoringFormContent>(draft.Value.Content);
        if (validated?.Reading is null) return FormProposalErrors.Invalid("reading");

        var sealedRequest = FormAuthoringJson.Read<CreateFormRequest>(draft.Value.Draft);
        var preview = validated with { Samples = FormDocumentAuthoringSamplePolicy.Project(validated, sealedRequest?.Questions, result.Samples) };
        var similar = await policy.CanSeeTemplatesAsync(owner, ct)
            ? await templates.FindAsync([.. choices.Select(choice => choice.Id)], result.SimilarTemplateId, ct) : null;
        var proposalId = Guid.NewGuid();
        var sealedProposal = new StructuredAuthoringProposal(proposalId, document.Id, owner, clock.GetUtcNow().UtcDateTime,
            StructuredAuthoringChannel.Home, StructuredAuthoringKind.Form, FormAuthoringJson.Write(preview), draft.Value.Draft);
        return new FormDocumentAuthoringProposal(sealedProposal, new(proposalId, preview, similar), document.LastChangedAtUtc);
    }

}
