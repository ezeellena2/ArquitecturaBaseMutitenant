using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public sealed record FormPlatformSettingsRow(int MaxFileMiB, uint Version)
{
    public int MaxLoadsPerSpreadsheet { get; init; } = FormDocumentLimits.Maximums.LoadsPerSpreadsheet;
    public int MaxPdfPages { get; init; } = FormDocumentLimits.Maximums.PdfPages;
    public int MaxRereadsPerPersonPerDay { get; init; } = FormDocumentLimits.Maximums.RereadsPerPersonPerDay;
    public int MaxSimilarDocumentsToSuggest { get; init; } = FormDocumentLimits.Maximums.SimilarDocumentsToSuggest;
    public int MaxProposedExpiryDays { get; init; } = FormDocumentLimits.Maximums.ProposedExpiryDays;
    public int MaxDiscardedRetentionDays { get; init; } = FormDocumentLimits.Maximums.DiscardedRetentionDays;
}
public sealed record FormOrganizationSettingsRow(int MaxFileMiB, uint Version)
{
    public FormDocumentLimits DocumentLimits { get; init; } = FormDocumentLimits.Defaults;
}

public interface IFormSettingsReader
{
    Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct);
    Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct);
}
