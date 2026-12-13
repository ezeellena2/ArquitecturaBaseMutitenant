using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Editar el máximo por archivo con la versión leída.</summary>
public sealed record UpdateFormSettingsHttpRequest(int? MaxFileMiB, uint? Version)
{
    public int? LoadsPerSpreadsheet { get; init; }
    public int? PdfPages { get; init; }
    public int? RereadsPerPersonPerDay { get; init; }
    public int? SimilarDocumentsToSuggest { get; init; }
    public int? ProposedExpiryDays { get; init; }
    public int? DiscardedRetentionDays { get; init; }

    internal UpdateFormSettingsRequest ToApplication() => new(MaxFileMiB, Version)
    {
        LoadsPerSpreadsheet = LoadsPerSpreadsheet,
        PdfPages = PdfPages,
        RereadsPerPersonPerDay = RereadsPerPersonPerDay,
        SimilarDocumentsToSuggest = SimilarDocumentsToSuggest,
        ProposedExpiryDays = ProposedExpiryDays,
        DiscardedRetentionDays = DiscardedRetentionDays,
    };
}
