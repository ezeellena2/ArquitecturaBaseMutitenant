using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El máximo de archivo que eligió una organización para sus próximas versiones.</summary>
public sealed class FormOrganizationSettings : Entity, ITenantOwned, IAuditable, IVersioned
{
    private FormOrganizationSettings() { }

    public Guid TenantId { get; private set; }
    public short MaxFileMiB { get; private set; } = FormFileLimits.DefaultFileMiB;
    public int? LoadsPerSpreadsheet { get; private set; }
    public int? PdfPages { get; private set; }
    public int? RereadsPerPersonPerDay { get; private set; }
    public int? SimilarDocumentsToSuggest { get; private set; }
    public int? ProposedExpiryDays { get; private set; }
    public int? DiscardedRetentionDays { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static FormOrganizationSettings Create() => new();

    /// <summary>Lee las opciones que eligió la organización, con los valores acordados para las filas anteriores.</summary>
    public FormDocumentLimits ReadDocumentLimits() => new(
        LoadsPerSpreadsheet ?? FormDocumentLimits.Defaults.LoadsPerSpreadsheet,
        PdfPages ?? FormDocumentLimits.Defaults.PdfPages,
        RereadsPerPersonPerDay ?? FormDocumentLimits.Defaults.RereadsPerPersonPerDay,
        SimilarDocumentsToSuggest ?? FormDocumentLimits.Defaults.SimilarDocumentsToSuggest,
        ProposedExpiryDays ?? FormDocumentLimits.Defaults.ProposedExpiryDays,
        DiscardedRetentionDays ?? FormDocumentLimits.Defaults.DiscardedRetentionDays);

    public Result UpdateDocumentLimits(FormDocumentLimits selected, FormDocumentLimits maximums)
    {
        if (!selected.IsWithin(maximums)) return FormSettingsErrors.Invalid;
        LoadsPerSpreadsheet = selected.LoadsPerSpreadsheet;
        PdfPages = selected.PdfPages;
        RereadsPerPersonPerDay = selected.RereadsPerPersonPerDay;
        SimilarDocumentsToSuggest = selected.SimilarDocumentsToSuggest;
        ProposedExpiryDays = selected.ProposedExpiryDays;
        DiscardedRetentionDays = selected.DiscardedRetentionDays;
        return Result.Success();
    }

    public Result Update(int maxFileMiB, int ceiling)
    {
        if (maxFileMiB < FormFileLimits.MinFileMiB || maxFileMiB > ceiling)
            return FormSettingsErrors.Invalid;
        MaxFileMiB = (short)maxFileMiB;
        return Result.Success();
    }
}
