using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>La publicación congela el contenido para todas las organizaciones y conserva su autoría.</summary>
public sealed class FormTemplateVersion : Entity, IGlobalSecurityAudited
{
    private FormTemplateVersion() { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid TemplateId { get; private set; }
    public int Number { get; private set; }
    public string Snapshot { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;
    public DateTime PublishedAtUtc { get; private set; }
    public Guid PublishedByUserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    internal static FormTemplateVersion Seal(Guid templateId, int number, FormTemplatePackage package, Guid operatorId,
        string reason, DateTime atUtc) => new()
        {
            TemplateId = templateId,
            Number = number,
            Snapshot = package.Json,
            Name = package.Name,
            ContentHash = package.ContentHash,
            PublishedAtUtc = atUtc,
            PublishedByUserId = operatorId,
            Reason = reason,
        };
}
