namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Solo la cantidad agregada de organizaciones que usaron la plantilla.</summary>
public sealed class FormTemplateUsage
{
    private FormTemplateUsage() { }

    public Guid TemplateId { get; private set; }
    public int UsedByCount { get; private set; }
}
