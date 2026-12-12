namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRecordCorrectionRequest(Guid VersionId, string? Answers, string? Reason, uint Version,
    IReadOnlyList<Guid> KeepFileIds, IReadOnlyList<FormEntryFileInput> Files)
{
    public override string ToString() => nameof(FormRecordCorrectionRequest);
}
