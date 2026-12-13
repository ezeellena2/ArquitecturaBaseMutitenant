using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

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
    public string? NormalizedName { get; private set; }
    public bool IsPrimary { get; private set; }
    public bool IsActive { get; private set; } = true;
    [NotAudited] public string? Profile { get; private set; }
    [NotAudited] public string Cases { get; private set; } = "[]";
    public string Limits { get; private set; } = "{}";

    public static AssistantAgent CreatePrimary() => new() { IsPrimary = true };

    public static AssistantAgent CopyFrom(AssistantAgent primary, string name, string? renamedProfile)
    {
        var copy = new AssistantAgent();
        copy.Update(name, renamedProfile, primary.Cases, primary.Limits);
        return copy;
    }

    public void Update(string name, string? profile, string cases, string limits)
    {
        SetName(name);
        Profile = profile;
        Cases = cases;
        Limits = limits;
    }

    public void SetName(string name)
    {
        Name = name.Trim();
        NormalizedName = Name.Length == 0 ? null : NameKey(Name);
    }

    /// <summary>La clave con la que compite un nombre por la unicidad de la organización.</summary>
    public static string NameKey(string name) => IdentifierNormalizer.NormalizeNameKey(name);

    public Result Deactivate()
    {
        if (IsPrimary) return ConversationAgentErrors.PrimaryRequired;
        IsActive = false;
        return Result.Success();
    }

    public void Reactivate() => IsActive = true;
}
