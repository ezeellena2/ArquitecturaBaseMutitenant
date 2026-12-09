namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public enum StructuredRecordFileKind
{
    Image,
    Document,
}

/// <summary>Metadatos visibles de un archivo de una respuesta; la Api sirve los bytes por separado.</summary>
public sealed record StructuredRecordFileResponse(Guid Id, Guid FieldId, string Name, StructuredRecordFileKind Kind,
    string MediaType, long Size, bool HasThumbnail)
{
    public const int MaxFilesPerResponse = 10;

    public override string ToString() => nameof(StructuredRecordFileResponse);
}
