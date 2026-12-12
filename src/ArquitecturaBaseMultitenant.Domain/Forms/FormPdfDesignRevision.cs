using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El diseño del PDF sellado se lee por id aunque se guarde una revisión posterior.</summary>
public sealed class FormPdfDesignRevision : Entity, ITenantOwned
{
    private FormPdfDesignRevision() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public int Revision { get; private set; }
    public string DesignJson { get; private set; } = "{}";
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormPdfDesignRevision Seal(Guid definitionId, int revision, string designJson, Guid userId, DateTime atUtc) => new()
    {
        DefinitionId = definitionId,
        Revision = revision,
        DesignJson = designJson,
        CreatedByUserId = userId,
        CreatedAtUtc = atUtc,
    };
}
