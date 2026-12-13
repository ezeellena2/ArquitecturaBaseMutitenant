using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>El tope guardado por la organización y el que aplica Plataforma.</summary>
public sealed record FormOrganizationSettingsResponse(int MaxFileMiB, int PlatformMaxFileMiB, uint Version)
{
    public int LoadsPerSpreadsheet { get; init; }
    public int PdfPages { get; init; }
    public int RereadsPerPersonPerDay { get; init; }
    public int SimilarDocumentsToSuggest { get; init; }
    public int ProposedExpiryDays { get; init; }
    public int DiscardedRetentionDays { get; init; }
    public int PlatformLoadsPerSpreadsheet { get; init; }
    public int PlatformPdfPages { get; init; }
    public int PlatformRereadsPerPersonPerDay { get; init; }
    public int PlatformSimilarDocumentsToSuggest { get; init; }
    public int PlatformProposedExpiryDays { get; init; }
    public int PlatformDiscardedRetentionDays { get; init; }
}

/// <summary>El tope de archivo guardado en Plataforma.</summary>
public sealed record FormPlatformSettingsResponse(int MaxFileMiB, uint Version)
{
    public int LoadsPerSpreadsheet { get; init; }
    public int PdfPages { get; init; }
    public int RereadsPerPersonPerDay { get; init; }
    public int SimilarDocumentsToSuggest { get; init; }
    public int ProposedExpiryDays { get; init; }
    public int DiscardedRetentionDays { get; init; }
}

public sealed record UpdateFormSettingsRequest(int? MaxFileMiB, uint? Version)
{
    public int? LoadsPerSpreadsheet { get; init; }
    public int? PdfPages { get; init; }
    public int? RereadsPerPersonPerDay { get; init; }
    public int? SimilarDocumentsToSuggest { get; init; }
    public int? ProposedExpiryDays { get; init; }
    public int? DiscardedRetentionDays { get; init; }

    internal bool HasDocumentLimits =>
        LoadsPerSpreadsheet is not null || PdfPages is not null || RereadsPerPersonPerDay is not null || SimilarDocumentsToSuggest is not null || ProposedExpiryDays is not null || DiscardedRetentionDays is not null;

    internal FormDocumentLimits MergeDocumentLimits(FormDocumentLimits before) => new FormDocumentLimits(
        LoadsPerSpreadsheet ?? before.LoadsPerSpreadsheet,
        PdfPages ?? before.PdfPages,
        RereadsPerPersonPerDay ?? before.RereadsPerPersonPerDay,
        SimilarDocumentsToSuggest ?? before.SimilarDocumentsToSuggest,
        ProposedExpiryDays ?? before.ProposedExpiryDays,
        DiscardedRetentionDays ?? before.DiscardedRetentionDays);
}
