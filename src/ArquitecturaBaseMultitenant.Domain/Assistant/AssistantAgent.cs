using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public sealed class AssistantAgent : Entity, ITenantOwned, IAuditable, IVersioned
{
    private AssistantAgent() { }
    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsPrimary { get; private set; }
    [NotAudited] public string? Profile { get; private set; }
    [NotAudited] public string Cases { get; private set; } = "[]";
    public string Limits { get; private set; } = "{}";

    public static AssistantAgent CreatePrimary() => new() { IsPrimary = true };

    public void Update(string name, string? profile, string cases, string limits)
    {
        Name = name;
        Profile = profile;
        Cases = cases;
        Limits = limits;
    }
}
