using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Un catálogo usado por el borrador o la versión activa de un formulario. La base mantiene esta proyección al escribir.</summary>
public sealed class FormCatalogUsageReference : ITenantOwned
{
    private FormCatalogUsageReference() { }

    public Guid TenantId { get; private set; }
    public Guid CatalogId { get; private set; }
    public Guid FormId { get; private set; }
    public bool IsActiveVersion { get; private set; }
}
