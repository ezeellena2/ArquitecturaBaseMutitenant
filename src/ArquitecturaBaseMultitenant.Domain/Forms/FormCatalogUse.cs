using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Evidencia histórica de uso. La ausencia de esta fila no certifica que el catálogo nunca se usó.</summary>
public sealed class FormCatalogUse : ITenantOwned
{
    private FormCatalogUse() { }

    public Guid TenantId { get; private set; }
    public Guid CatalogId { get; private set; }
}
