namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Datos internos para comparar reintentos y conservar cualquier objeto ya adoptado.</summary>
public sealed record FormRecordFileFingerprintRow(Guid FieldId, short Position, string Sha256, string FileName,
    long ByteLength, string StorageKey)
{
    public bool IsDocumentOriginal { get; init; }

    public override string ToString() => nameof(FormRecordFileFingerprintRow);
}
