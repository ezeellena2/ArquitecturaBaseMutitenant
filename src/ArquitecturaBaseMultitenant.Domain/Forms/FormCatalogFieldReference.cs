using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Uso de un campo de catálogo por una pregunta, en su presentación o en un filtro por destinatario.</summary>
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
    public string QuestionLabel { get; private set; } = string.Empty;
    public int QuestionPosition { get; private set; }
}
