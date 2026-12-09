using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

/// <summary>Acceso que la organización administra y cuya identidad sobrevive a la rotación del secreto.</summary>
public sealed class IntegrationCredential : Entity, ITenantOwned, IAuditable, IVersioned
{
    public const int NameMaxLength = 80;
    public const int ExpiryNoticeDays = 7;

    private IntegrationCredential() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string Prefix { get; private set; } = string.Empty;
    public string Last4 { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public IntegrationCredentialCreatorKind CreatorKind { get; private set; }
    public Guid CreatorId { get; private set; }
    public uint Version { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static IntegrationCredential Create(string name, string? description, string prefix, string last4,
        DateTime expiresAtUtc, Guid creatorId, IntegrationCredentialCreatorKind creatorKind)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(creatorId, Guid.Empty);
        var credential = new IntegrationCredential
        {
            CreatorId = creatorId,
            CreatorKind = creatorKind,
        };
        credential.SetDetails(name, description);
        credential.SetSecretReference(prefix, last4, expiresAtUtc);
        return credential;
    }

    public IntegrationCredentialStatus GetStatus(DateTime utcNow)
    {
        if (RevokedAtUtc is not null) return IntegrationCredentialStatus.Revoked;
        return ExpiresAtUtc <= utcNow ? IntegrationCredentialStatus.Expired : IntegrationCredentialStatus.Active;
    }

    public Result Edit(string name, string? description)
    {
        if (RevokedAtUtc is not null) return IntegrationCredentialErrors.AlreadyRevoked;
        SetDetails(name, description);
        return Result.Success();
    }

    public Result Rotate(string prefix, string last4, DateTime expiresAtUtc)
    {
        if (RevokedAtUtc is not null) return IntegrationCredentialErrors.AlreadyRevoked;
        SetSecretReference(prefix, last4, expiresAtUtc);
        return Result.Success();
    }

    public Result Revoke(DateTime utcNow)
    {
        if (RevokedAtUtc is not null) return IntegrationCredentialErrors.AlreadyRevoked;
        RevokedAtUtc = utcNow;
        return Result.Success();
    }

    private void SetDetails(string name, string? description)
    {
        Name = name;
        NormalizedName = IdentifierNormalizer.NormalizeKey(name);
        Description = description;
    }

    private void SetSecretReference(string prefix, string last4, DateTime expiresAtUtc)
    {
        Prefix = prefix;
        Last4 = last4;
        ExpiresAtUtc = expiresAtUtc;
    }
}
