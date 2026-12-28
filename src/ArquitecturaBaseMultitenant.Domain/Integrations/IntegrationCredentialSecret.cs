using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

/// <summary>Índice de autenticación antes de resolver el tenant. Nunca contiene el secreto original.</summary>
public sealed class IntegrationCredentialSecret : Entity
{
    public const int PrefixLength = 8;
    public const int Last4Length = 4;
    public const int HashLength = 32;

    /// <summary>Intervalo técnico entre escrituras del último uso, también entre réplicas.</summary>
    public static readonly TimeSpan UsageWriteInterval = TimeSpan.FromMinutes(1);

    private IntegrationCredentialSecret() { }

    public Guid TenantId { get; private set; }
    public Guid CredentialId { get; private set; }
    public string Prefix { get; private set; } = string.Empty;
    [NotAudited]
    public byte[] Hash { get; private set; } = [];
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    // El pulso de uso no modifica el xmin de la ficha que se edita, y se conserva al rotar.
    public DateTime? LastUsedAtUtc { get; private set; }
    // La fecha de vencimiento que ya generó un aviso sigue registrada aunque roten la credencial.
    public DateTime? ExpiryNoticeForUtc { get; private set; }

    public static IntegrationCredentialSecret Create(Guid tenantId, Guid credentialId, string prefix, byte[] hash,
        DateTime expiresAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(credentialId, Guid.Empty);
        var secret = new IntegrationCredentialSecret { TenantId = tenantId, CredentialId = credentialId };
        secret.Rotate(prefix, hash, expiresAtUtc);
        return secret;
    }

    public void Rotate(string prefix, byte[] hash, DateTime expiresAtUtc)
    {
        ArgumentNullException.ThrowIfNull(hash);
        ArgumentOutOfRangeException.ThrowIfNotEqual(hash.Length, HashLength);
        if (RevokedAtUtc is not null) throw new InvalidOperationException("A revoked credential cannot rotate.");
        Prefix = prefix;
        Hash = hash;
        ExpiresAtUtc = expiresAtUtc;
    }

    public void Revoke(DateTime utcNow) => RevokedAtUtc = utcNow;

    public bool RecordExpiryNotice()
    {
        if (ExpiryNoticeForUtc == ExpiresAtUtc) return false;
        ExpiryNoticeForUtc = ExpiresAtUtc;
        return true;
    }
}
