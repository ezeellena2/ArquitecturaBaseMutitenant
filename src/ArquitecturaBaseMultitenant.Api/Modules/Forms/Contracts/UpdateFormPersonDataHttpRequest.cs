using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Guardar un dato de las personas con la versión leída (E16): la clave no viaja, porque no cambia. Cambiar el tipo o el catálogo
/// de un dato con valores pide <c>confirmValueRemoval</c>.
/// </summary>
public sealed record UpdateFormPersonDataHttpRequest(string? Name, FormPersonDataType? Type, Guid? CatalogId, bool? IsActive,
    uint? Version, bool? ConfirmValueRemoval)
{
    public override string ToString() => nameof(UpdateFormPersonDataHttpRequest);
}
