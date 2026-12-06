namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// «Como si lo recibiera» (E16): la persona de ejemplo, si la pregunta elige varias, sus filtros sin guardar y su presentación
/// (<c>null</c>, la del catálogo). No escribe nada.
/// </summary>
public sealed record FormCatalogOfferPreviewHttpRequest(Guid? SampleMemberId, bool? Multiple,
    IReadOnlyList<FormRecipientFilterHttpInput>? Filters, FormCatalogPresentationHttpInput? Presentation)
{
    public override string ToString() => nameof(FormCatalogOfferPreviewHttpRequest);
}
