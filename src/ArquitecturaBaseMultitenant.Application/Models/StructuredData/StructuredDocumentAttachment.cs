namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>Documento de la sesión verificado en la organización antes de armar el Flow.</summary>
public sealed record StructuredDocumentAttachment(Guid DocumentId, Guid AttachmentFieldId, string FileName)
{
    public override string ToString() => nameof(StructuredDocumentAttachment);
}
