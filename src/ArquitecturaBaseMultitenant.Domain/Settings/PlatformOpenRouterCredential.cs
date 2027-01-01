using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Settings;

/// <summary>Única conexión general. Conserva el autor de la última rotación al probar la clave vigente.</summary>
public sealed class PlatformOpenRouterCredential : Entity, IGlobalSecurityAudited, IVersioned
{
    private PlatformOpenRouterCredential() : base(PlatformOpenRouterConnection.SingletonId) { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    [NotAudited]
    public string ProtectedKey { get; private set; } = null!;
    public Guid ChangedBy { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }
    public DateTime LastTestedAtUtc { get; private set; }
    public bool LastTestSucceeded { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static PlatformOpenRouterCredential Create(PlatformOpenRouterConnection connection)
    {
        var row = new PlatformOpenRouterCredential();
        row.Apply(connection);
        return row;
    }

    public PlatformOpenRouterConnection Snapshot() =>
        new(ProtectedKey, ChangedBy, ChangedAtUtc, LastTestedAtUtc, LastTestSucceeded);

    public void Apply(PlatformOpenRouterConnection connection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.ProtectedKey);
        if (connection.ChangedBy == Guid.Empty || connection.ChangedAtUtc.Kind != DateTimeKind.Utc
            || connection.LastTestedAtUtc.Kind != DateTimeKind.Utc || connection.LastTestedAtUtc < LastTestedAtUtc)
            throw new ArgumentException("Invalid connection state.", nameof(connection));

        ProtectedKey = connection.ProtectedKey;
        ChangedBy = connection.ChangedBy;
        ChangedAtUtc = connection.ChangedAtUtc;
        LastTestedAtUtc = connection.LastTestedAtUtc;
        LastTestSucceeded = connection.LastTestSucceeded;
    }
}
