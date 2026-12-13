using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormSettingsReader(ApplicationDbContext context, ITenantContext tenant) : IFormSettingsReader
{
    public Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) => context.Set<FormPlatformSettings>().AsNoTracking()
        .Where(settings => settings.Id == FormPlatformSettings.SingletonId)
        .Select(settings => new FormPlatformSettingsRow(settings.MaxFileMiB, settings.Version)
        {
            MaxLoadsPerSpreadsheet = settings.MaxLoadsPerSpreadsheet ?? FormDocumentLimits.Maximums.LoadsPerSpreadsheet,
            MaxPdfPages = settings.MaxPdfPages ?? FormDocumentLimits.Maximums.PdfPages,
            MaxRereadsPerPersonPerDay = settings.MaxRereadsPerPersonPerDay ?? FormDocumentLimits.Maximums.RereadsPerPersonPerDay,
            MaxSimilarDocumentsToSuggest = settings.MaxSimilarDocumentsToSuggest ?? FormDocumentLimits.Maximums.SimilarDocumentsToSuggest,
            MaxProposedExpiryDays = settings.MaxProposedExpiryDays ?? FormDocumentLimits.Maximums.ProposedExpiryDays,
            MaxDiscardedRetentionDays = settings.MaxDiscardedRetentionDays ?? FormDocumentLimits.Maximums.DiscardedRetentionDays,
        }).SingleOrDefaultAsync(ct);

    public Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return context.Set<FormOrganizationSettings>().AsNoTracking().Where(settings => settings.TenantId == organization)
            .Select(settings => new FormOrganizationSettingsRow(settings.MaxFileMiB, settings.Version)
            {
                DocumentLimits = new FormDocumentLimits(
                        settings.LoadsPerSpreadsheet ?? FormDocumentLimits.Defaults.LoadsPerSpreadsheet,
                        settings.PdfPages ?? FormDocumentLimits.Defaults.PdfPages,
                        settings.RereadsPerPersonPerDay ?? FormDocumentLimits.Defaults.RereadsPerPersonPerDay,
                        settings.SimilarDocumentsToSuggest ?? FormDocumentLimits.Defaults.SimilarDocumentsToSuggest,
                        settings.ProposedExpiryDays ?? FormDocumentLimits.Defaults.ProposedExpiryDays,
                        settings.DiscardedRetentionDays ?? FormDocumentLimits.Defaults.DiscardedRetentionDays),
            }).SingleOrDefaultAsync(ct);
    }
}
