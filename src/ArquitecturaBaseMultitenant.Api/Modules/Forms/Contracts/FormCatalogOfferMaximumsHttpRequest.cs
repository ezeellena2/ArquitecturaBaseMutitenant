namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>El máximo por persona de una pregunta con sus filtros sin guardar (E16, precisión 7). No escribe nada.</summary>
public sealed record FormCatalogOfferMaximumsHttpRequest(bool? Multiple, IReadOnlyList<FormRecipientFilterHttpInput>? Filters)
{
    public override string ToString() => nameof(FormCatalogOfferMaximumsHttpRequest);
}
