namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentCaptureFileReader
{
    Task<FormDocumentCaptureFileRow?> FindAsync(Guid documentId, Guid fileId, Guid fieldId, CancellationToken ct);
}

public sealed record FormDocumentCaptureFileRow(Guid FileId, Guid FieldId, string FileName, string MediaType, long ByteLength, bool HasThumbnail)
{
    public override string ToString() => nameof(FormDocumentCaptureFileRow);
}
