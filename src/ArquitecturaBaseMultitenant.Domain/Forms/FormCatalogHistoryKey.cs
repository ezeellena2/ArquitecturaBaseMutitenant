using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Alta bajo captura o procedencia de una opción ya retirada. No incluye el contenido del catálogo.</summary>
public sealed class FormCatalogHistoryKey : ITenantOwned
{
    private FormCatalogHistoryKey() { }

    public Guid TenantId { get; private set; }
    public bool IsOption { get; private set; }
    public Guid ReferenceId { get; private set; }
    public Guid CatalogId { get; private set; }

    /// <summary>Revisión local de los escritores al nacer. Nunca se completa retrospectivamente.</summary>
    public byte[]? CaptureRevision { get; private set; }
}
