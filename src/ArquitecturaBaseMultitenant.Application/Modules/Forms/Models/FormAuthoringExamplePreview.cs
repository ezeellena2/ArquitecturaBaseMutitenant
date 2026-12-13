namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Datos de la vista de autoría que no se reenvían al modelo en otros turnos.</summary>
internal sealed record FormAuthoringExamplePreview(IReadOnlyList<FormDocumentFieldResponse> Samples, FormDocumentSimilarTemplateResponse? SimilarTemplate)
{
    public override string ToString() => nameof(FormAuthoringExamplePreview);
}
