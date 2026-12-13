using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsModuleLimitContributor(IFormSettingsReader settings) : IModuleLimitContributor
{
    internal const string MaxFileMiBKey = "forms.maxFileMiB";
    internal const string LoadsPerSpreadsheetKey = "forms.loadsPerSpreadsheet";
    internal const string PdfPagesKey = "forms.pdfPages";
    internal const string RereadsPerPersonPerDayKey = "forms.rereadsPerPersonPerDay";
    internal const string SimilarDocumentsToSuggestKey = "forms.similarDocumentsToSuggest";
    internal const string ProposedExpiryDaysKey = "forms.proposedExpiryDays";
    internal const string DiscardedRetentionDaysKey = "forms.discardedRetentionDays";

    public IReadOnlyList<ModuleLimitDefinition> Limits { get; } =
    [
        new(MaxFileMiBKey, ModuleLimitKind.Count, FormFileLimits.DefaultFileMiB, FormFileLimits.MinFileMiB),
        new(LoadsPerSpreadsheetKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.LoadsPerSpreadsheet, FormDocumentLimits.Minimums.LoadsPerSpreadsheet),
        new(PdfPagesKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.PdfPages, FormDocumentLimits.Minimums.PdfPages),
        new(RereadsPerPersonPerDayKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.RereadsPerPersonPerDay, FormDocumentLimits.Minimums.RereadsPerPersonPerDay),
        new(SimilarDocumentsToSuggestKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.SimilarDocumentsToSuggest, FormDocumentLimits.Minimums.SimilarDocumentsToSuggest),
        new(ProposedExpiryDaysKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.ProposedExpiryDays, FormDocumentLimits.Minimums.ProposedExpiryDays),
        new(DiscardedRetentionDaysKey, ModuleLimitKind.Count, FormDocumentLimits.Defaults.DiscardedRetentionDays, FormDocumentLimits.Minimums.DiscardedRetentionDays),
    ];

    public async Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken) =>
        ReadMaximum(key, await settings.FindPlatformAsync(cancellationToken));

    public async Task<IReadOnlyDictionary<string, ModuleLimitValue>> ReadPlatformMaximumsAsync(IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken)
    {
        var platform = await settings.FindPlatformAsync(cancellationToken);
        return keys.ToDictionary(key => key, key => ReadMaximum(key, platform), StringComparer.Ordinal);
    }

    private static ModuleLimitValue ReadMaximum(string key, FormPlatformSettingsRow? platform) =>
        new(key switch
        {
            MaxFileMiBKey => platform?.MaxFileMiB ?? FormFileLimits.DefaultFileMiB,
            LoadsPerSpreadsheetKey => platform?.MaxLoadsPerSpreadsheet ?? FormDocumentLimits.Maximums.LoadsPerSpreadsheet,
            PdfPagesKey => platform?.MaxPdfPages ?? FormDocumentLimits.Maximums.PdfPages,
            RereadsPerPersonPerDayKey => platform?.MaxRereadsPerPersonPerDay ?? FormDocumentLimits.Maximums.RereadsPerPersonPerDay,
            SimilarDocumentsToSuggestKey => platform?.MaxSimilarDocumentsToSuggest ?? FormDocumentLimits.Maximums.SimilarDocumentsToSuggest,
            ProposedExpiryDaysKey => platform?.MaxProposedExpiryDays ?? FormDocumentLimits.Maximums.ProposedExpiryDays,
            DiscardedRetentionDaysKey => platform?.MaxDiscardedRetentionDays ?? FormDocumentLimits.Maximums.DiscardedRetentionDays,
            _ => throw new ArgumentException("This limit is not declared by Forms.", nameof(key)),
        }, null);
}
