namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormEntrySubmitRequest(Guid VersionId, string? Answers, IReadOnlyList<FormEntryFileInput> Files)
{
    public override string ToString() => nameof(FormEntrySubmitRequest);
}

public sealed record FormEntryFileInput(string PartName, string FileName, string? MediaType, long Length, Func<Stream> OpenRead)
{
    public override string ToString() => nameof(FormEntryFileInput);
}
