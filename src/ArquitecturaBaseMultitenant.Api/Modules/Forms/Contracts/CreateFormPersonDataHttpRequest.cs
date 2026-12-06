using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// El alta de un dato de las personas (E16): la clave nace del nombre en la pantalla y queda fija al guardar (130); uno de tipo
/// <c>Catalog</c> lleva su catálogo a mano activo.
/// </summary>
public sealed record CreateFormPersonDataHttpRequest(string? Name, string? Key, FormPersonDataType? Type, Guid? CatalogId)
{
    public override string ToString() => nameof(CreateFormPersonDataHttpRequest);
}
