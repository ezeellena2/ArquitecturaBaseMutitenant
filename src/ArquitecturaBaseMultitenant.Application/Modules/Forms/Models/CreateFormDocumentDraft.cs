namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Sin <c>TemplateId</c> crea el borrador propuesto; con él, la copia de esa plantilla, con su nombre, su prefijo y su carpeta.</summary>
public sealed record CreateFormDocumentDraft(Guid? ProposalId, Guid? TemplateId, string? Name, string? Prefix, Guid? FolderId = null)
{
    public override string ToString() => nameof(CreateFormDocumentDraft);
}
