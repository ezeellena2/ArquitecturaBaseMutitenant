using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Settings;

/// <summary>Cuenta técnica única de Plataforma. La prueba candidata no sustituye la conexión que usan los módulos.</summary>
public sealed class PlatformJiraConnection : Entity, IGlobalSecurityAudited, IVersioned
{
    public const string SingletonIdValue = "00000000-0000-0000-0000-000000000021";
    public static readonly Guid SingletonId = new(SingletonIdValue);
    public const int MaxSiteLength = 2048;
    public const int MaxKeyLength = 4096;

    private PlatformJiraConnection() : base(SingletonId) { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public string Site { get; private set; } = null!;
    public Email AccountEmail { get; private set; } = null!;
    public string AccountId { get; private set; } = null!;
    public string ProtectedKey { get; private set; } = null!;
    public DateTime LastTestedAtUtc { get; private set; }
    public bool LastTestSucceeded { get; private set; }
    public Guid ChangedBy { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static PlatformJiraConnection Create() => new();

    /// <summary>Solo el origen canónico de un sitio de Jira Cloud. Se verifica también la entrada antes de normalizar la ruta.</summary>
    public static string? NormalizeSite(string? value)
    {
        const string suffix = ".atlassian.net";
        if (value is not { Length: > 0 and <= MaxSiteLength } || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.HostNameType != UriHostNameType.Dns
            || !uri.Host.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var label = uri.Host[..^suffix.Length];
        if (label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-'
            || !label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return null;
        var site = "https://" + uri.Host;
        return value.Equals(site, StringComparison.OrdinalIgnoreCase) || value.Equals(site + "/", StringComparison.OrdinalIgnoreCase)
            ? site : null;
    }

    public Result Activate(string site, Email email, string accountId, string protectedKey, Guid operatorId,
        DateTime testedAtUtc, DateTime nowUtc)
    {
        var normalized = NormalizeSite(site);
        if (normalized is null || email is null || string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(protectedKey)
            || operatorId == Guid.Empty || testedAtUtc.Kind != DateTimeKind.Utc || nowUtc.Kind != DateTimeKind.Utc)
            return RequestErrors.InvalidRequest;
        if (testedAtUtc > nowUtc || nowUtc - testedAtUtc >= PlatformSession.RecentProofWindow || testedAtUtc < LastTestedAtUtc
            || Site is not null && (Site != normalized || AccountEmail != email || AccountId != accountId))
            return RequestErrors.ConcurrencyConflict;
        Site = normalized;
        AccountEmail = email;
        AccountId = accountId;
        ProtectedKey = protectedKey;
        ChangedBy = operatorId;
        ChangedAtUtc = nowUtc;
        RecordCheck(true, testedAtUtc);
        return Result.Success();
    }

    public void RecordCheck(bool success, DateTime testedAtUtc)
    {
        if (testedAtUtc.Kind != DateTimeKind.Utc || testedAtUtc < LastTestedAtUtc) return;
        LastTestedAtUtc = testedAtUtc;
        LastTestSucceeded = success;
    }
}
