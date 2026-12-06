namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Guardar los valores de una persona por delta (E16): por la identidad de cada dato, ausente se conserva y <c>null</c> lo limpia;
/// un texto va tal cual y uno de catálogo, con la identidad de su opción. <c>version</c> es <c>null</c> si todavía no tiene valores.
/// </summary>
public sealed record UpdateMemberPersonDataHttpRequest(IReadOnlyDictionary<Guid, string?>? Values, uint? Version)
{
    public override string ToString() => nameof(UpdateMemberPersonDataHttpRequest);
}
