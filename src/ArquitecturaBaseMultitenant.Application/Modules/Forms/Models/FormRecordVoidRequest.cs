namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRecordVoidRequest(string? Reason, uint Version)
{
    public override string ToString() => nameof(FormRecordVoidRequest);
}
