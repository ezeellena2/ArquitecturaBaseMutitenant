namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormDocumentRecordRequest(uint Version, bool ConfirmRepeated, string? Answers, IReadOnlyList<FormEntryFileInput> Files)
{
    public override string ToString() => nameof(FormDocumentRecordRequest);
}
