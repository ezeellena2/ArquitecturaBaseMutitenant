using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class AssistantKnowledge : Entity, ITenantOwned, IAuditable, IVersioned
{
    private AssistantKnowledge() { }
    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    [NotAudited] public string Sections { get; private set; } = "{}";

    public static AssistantKnowledge Create(string sections) => new() { Sections = sections };

    public void Update(string sections) => Sections = sections;
}
