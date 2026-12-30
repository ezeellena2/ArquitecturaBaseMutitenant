using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Calcula los límites de la organización con los topes del módulo y los valores elegidos.</summary>
internal sealed class FormSettingsResolver(IFormSettingsReader reader, ModuleLimitResolver limits, ITenantContext tenant)
    : IFormDocumentRetentionPolicy, IFormFileLimitPolicy
{
    private static readonly string[] DocumentKeys =
    [
        FormsModuleLimitContributor.LoadsPerSpreadsheetKey, FormsModuleLimitContributor.PdfPagesKey,
        FormsModuleLimitContributor.RereadsPerPersonPerDayKey, FormsModuleLimitContributor.SimilarDocumentsToSuggestKey,
        FormsModuleLimitContributor.ProposedExpiryDaysKey, FormsModuleLimitContributor.DiscardedRetentionDaysKey,
    ];
    private static readonly string[] SettingsKeys = [FormsModuleLimitContributor.MaxFileMiBKey, .. DocumentKeys];

    public Task<ModuleLimitCeiling> OrganizationCeilingAsync(CancellationToken ct) =>
        limits.ResolveAsync(FormsModuleLimitContributor.MaxFileMiBKey, tenant.RequiredTenantId, ct);

    public async Task<(ModuleLimitCeiling Files, FormDocumentLimits Documents)> ReadCeilingsAsync(CancellationToken ct)
    {
        var ceilings = await limits.ResolveManyAsync(SettingsKeys, tenant.RequiredTenantId, ct);
        return (ceilings[FormsModuleLimitContributor.MaxFileMiBKey], DocumentLimits(ceilings, null));
    }

    public async Task<FormDocumentLimits> EffectiveDocumentLimitsAsync(CancellationToken ct)
    {
        var row = await reader.FindOrganizationAsync(ct);
        var ceilings = await limits.ResolveManyAsync(DocumentKeys, tenant.RequiredTenantId, ct);
        return DocumentLimits(ceilings, row?.DocumentLimits ?? FormDocumentLimits.Defaults);
    }

    private static FormDocumentLimits DocumentLimits(IReadOnlyDictionary<string, ModuleLimitCeiling> ceilings, FormDocumentLimits? selected)
    {
        int Value(string key, int? choice) => selected is null ? ceilings[key].Count!.Value : ceilings[key].Effective(choice);

        return new FormDocumentLimits(
            Value(FormsModuleLimitContributor.LoadsPerSpreadsheetKey, selected?.LoadsPerSpreadsheet),
            Value(FormsModuleLimitContributor.PdfPagesKey, selected?.PdfPages),
            Value(FormsModuleLimitContributor.RereadsPerPersonPerDayKey, selected?.RereadsPerPersonPerDay),
            Value(FormsModuleLimitContributor.SimilarDocumentsToSuggestKey, selected?.SimilarDocumentsToSuggest),
            Value(FormsModuleLimitContributor.ProposedExpiryDaysKey, selected?.ProposedExpiryDays),
            Value(FormsModuleLimitContributor.DiscardedRetentionDaysKey, selected?.DiscardedRetentionDays));
    }

    public async Task<FormOrganizationSettingsResponse> ReadOrganizationAsync(CancellationToken ct)
    {
        var row = await reader.FindOrganizationAsync(ct);
        var (ceiling, maxima) = await ReadCeilingsAsync(ct);
        var selected = row?.DocumentLimits ?? FormDocumentLimits.Defaults;
        return new(row?.MaxFileMiB ?? ceiling.Effective(null), ceiling.Count!.Value, row?.Version ?? 0)
        {
            LoadsPerSpreadsheet = selected.LoadsPerSpreadsheet,
            PdfPages = selected.PdfPages,
            RereadsPerPersonPerDay = selected.RereadsPerPersonPerDay,
            SimilarDocumentsToSuggest = selected.SimilarDocumentsToSuggest,
            ProposedExpiryDays = selected.ProposedExpiryDays,
            DiscardedRetentionDays = selected.DiscardedRetentionDays,
            PlatformLoadsPerSpreadsheet = maxima.LoadsPerSpreadsheet,
            PlatformPdfPages = maxima.PdfPages,
            PlatformRereadsPerPersonPerDay = maxima.RereadsPerPersonPerDay,
            PlatformSimilarDocumentsToSuggest = maxima.SimilarDocumentsToSuggest,
            PlatformProposedExpiryDays = maxima.ProposedExpiryDays,
            PlatformDiscardedRetentionDays = maxima.DiscardedRetentionDays,
        };
    }

    public async Task<int> EffectiveMaxFileMiBAsync(CancellationToken ct)
    {
        var row = await reader.FindOrganizationAsync(ct);
        return (await OrganizationCeilingAsync(ct)).Effective(row?.MaxFileMiB);
    }
}
