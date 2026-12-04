using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// La barrera de una persona para las operaciones de archivo de los catálogos (C11): una por persona en la organización, que se
/// toma sin esperar, vence sola y se suelta al terminar. Es técnica, sin auditoría; se toma con un <c>INSERT … ON CONFLICT</c> que
/// pisa solo una vencida.
/// </summary>
public sealed class FormWorkLease : Entity, ITenantOwned
{
    /// <summary>Cuánto vive una barrera si el proceso se cae sin soltarla.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    /// <summary>Cuánto puede durar como máximo una barrera aunque siga renovándose (KAN-147): al llegar, deja de renovarse y vence sola.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(5);

    private FormWorkLease() { }
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public FormWorkLeaseLane Lane { get; private set; }
    public FormWorkLeaseKind Kind { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }

    public static FormWorkLeaseLane LaneOf(FormWorkLeaseKind kind)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        return kind == FormWorkLeaseKind.RecordExport ? FormWorkLeaseLane.Records : FormWorkLeaseLane.Catalogs;
    }

    public static FormWorkLease Create(Guid userId, FormWorkLeaseKind kind, DateTime nowUtc) =>
        Create(userId, LaneOf(kind), kind, nowUtc);

    public static FormWorkLease Create(Guid userId, FormWorkLeaseLane lane, FormWorkLeaseKind kind, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user is required.", nameof(userId));
        if (!Enum.IsDefined(lane)) throw new ArgumentOutOfRangeException(nameof(lane));
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (LaneOf(kind) != lane) throw new ArgumentException("The lease kind does not belong to the requested lane.", nameof(kind));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return new FormWorkLease { UserId = userId, Lane = lane, Kind = kind, ExpiresAtUtc = nowUtc + Lifetime };
    }

    public static FormWorkLease RecordExport(Guid userId, DateTime nowUtc) =>
        Create(userId, FormWorkLeaseLane.Records, FormWorkLeaseKind.RecordExport, nowUtc);

    public bool IsExpired(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return ExpiresAtUtc <= nowUtc;
    }
}

/// <summary>Carril de la barrera por persona (E15, §Datos): catálogos (E12) y exportación de respuestas (E15) no se bloquean entre sí.</summary>
public enum FormWorkLeaseLane
{
    Catalogs,
    Records,
}

/// <summary>Qué operación de archivo tiene tomada la barrera.</summary>
public enum FormWorkLeaseKind
{
    Preview,
    Apply,
    Export,
    RecordExport,
}
