using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Uso de un campo de catálogo en una presentación, un filtro por destinatario o una fórmula.</summary>
public sealed class FormCatalogFieldReference : ITenantOwned
{
    private FormCatalogFieldReference() { }

    public Guid TenantId { get; private set; }
    public Guid CatalogId { get; private set; }
    public Guid CatalogFieldId { get; private set; }
    public Guid FormId { get; private set; }
    public Guid QuestionFieldId { get; private set; }
    public bool IsActiveVersion { get; private set; }
    public bool ByFilter { get; private set; }
    public bool ByCalculation { get; private set; }
    public string QuestionLabel { get; private set; } = string.Empty;
    public int QuestionPosition { get; private set; }
}
