namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Los rangos aprobados de configuración para documentos recibidos.</summary>
public sealed record FormDocumentLimits(int LoadsPerSpreadsheet, int PdfPages, int RereadsPerPersonPerDay,
    int SimilarDocumentsToSuggest, int ProposedExpiryDays, int DiscardedRetentionDays)
{
    public static FormDocumentLimits Minimums { get; } = new(1, 1, 1, 2, 1, 1);
    public static FormDocumentLimits Defaults { get; } = new(3, 10, 5, 3, 90, 90);
    public static FormDocumentLimits Maximums { get; } = new(10, 10, 100, 20, 3650, 3650);

    public bool IsWithin(FormDocumentLimits maximums) =>
        IsWithin(LoadsPerSpreadsheet, Minimums.LoadsPerSpreadsheet, maximums.LoadsPerSpreadsheet)
        && IsWithin(PdfPages, Minimums.PdfPages, maximums.PdfPages)
        && IsWithin(RereadsPerPersonPerDay, Minimums.RereadsPerPersonPerDay, maximums.RereadsPerPersonPerDay)
        && IsWithin(SimilarDocumentsToSuggest, Minimums.SimilarDocumentsToSuggest, maximums.SimilarDocumentsToSuggest)
        && IsWithin(ProposedExpiryDays, Minimums.ProposedExpiryDays, maximums.ProposedExpiryDays)
        && IsWithin(DiscardedRetentionDays, Minimums.DiscardedRetentionDays, maximums.DiscardedRetentionDays);

    private static bool IsWithin(int value, int minimum, int maximum) => value >= minimum && value <= maximum;
}
