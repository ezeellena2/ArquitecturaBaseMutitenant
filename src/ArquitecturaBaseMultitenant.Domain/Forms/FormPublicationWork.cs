using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Registro técnico global en <c>platform.FormPublicationWorks</c> para descubrir publicaciones listas sin recorrer todas las
/// organizaciones ni guardar contenido de negocio (E14, §3 y T4; molde <c>AssistantTurnWork</c>).
/// </summary>
public sealed class FormPublicationWork : Entity
{
    public static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(15);

    private FormPublicationWork() { }
    private FormPublicationWork(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public Guid ActorUserId { get; private set; }
    public string Culture { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = string.Empty;
    public FormPublicationWorkStatus Status { get; private set; } = FormPublicationWorkStatus.Pending;
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    public DateTime? NextCheckAtUtc { get; private set; }
    public int Attempts { get; private set; }

    public bool IsTerminal => Status is FormPublicationWorkStatus.Completed or FormPublicationWorkStatus.Failed;

    public static FormPublicationWork Create(Guid publicationId, Guid tenantId, Guid actorUserId, string culture,
        string timeZoneId, DateTime? nextCheckAtUtc = null)
    {
        if (publicationId == Guid.Empty || tenantId == Guid.Empty || actorUserId == Guid.Empty)
            throw new ArgumentException("A complete publication work binding is required.");
        if (nextCheckAtUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("UTC timestamp required.", nameof(nextCheckAtUtc));
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        if (culture.Trim().Length > TextLimits.ShortName) throw new ArgumentException("Culture is too long.", nameof(culture));
        if (timeZoneId.Trim().Length > TextLimits.ShortName) throw new ArgumentException("TimeZoneId is too long.", nameof(timeZoneId));

        return new FormPublicationWork(publicationId)
        {
            TenantId = tenantId,
            ActorUserId = actorUserId,
            Culture = culture.Trim(),
            TimeZoneId = timeZoneId.Trim(),
            Status = FormPublicationWorkStatus.Pending,
            NextCheckAtUtc = nextCheckAtUtc,
            Attempts = 0,
        };
    }

    public bool Claim(DateTime nowUtc, TimeSpan leaseDuration)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || leaseDuration <= TimeSpan.Zero)
            throw new ArgumentException("A positive UTC lease is required.");
        if (IsTerminal) return false;
        if (IsLeasedAt(nowUtc)) return false;
        if (Status == FormPublicationWorkStatus.Pending && NextCheckAtUtc > nowUtc) return false;

        Status = FormPublicationWorkStatus.Running;
        LeaseExpiresAtUtc = LeaseEnd(nowUtc, leaseDuration);
        return true;
    }

    /// <summary>
    /// Renueva el lease mientras la copia que lo tomó sigue llamando al canal (§6.4): solo si sigue <c>Running</c> con el mismo
    /// vencimiento que recibió esa copia, que hace de testigo. Si otra copia la retomó, el vencimiento cambió y no renueva.
    /// </summary>
    public bool Renew(DateTime expectedLeaseExpiresAtUtc, DateTime nowUtc, TimeSpan leaseDuration)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || expectedLeaseExpiresAtUtc.Kind != DateTimeKind.Utc || leaseDuration <= TimeSpan.Zero)
            throw new ArgumentException("A positive UTC lease is required.");
        if (!IsHeldBy(expectedLeaseExpiresAtUtc)) return false;

        LeaseExpiresAtUtc = LeaseEnd(nowUtc, leaseDuration);
        return true;
    }

    /// <summary>
    /// Si el reclamo sigue siendo de la copia que recibió ese vencimiento (su testigo, el último que renovó): sigue <c>Running</c> y nadie
    /// la retomó ni la cerró. Un resultado del canal se aplica solo así, para que una copia que perdió el lease no pise a la otra.
    /// </summary>
    public bool IsHeldBy(DateTime leaseExpiresAtUtc) =>
        Status == FormPublicationWorkStatus.Running && LeaseExpiresAtUtc == leaseExpiresAtUtc;

    /// <summary>
    /// Si una copia del worker la tiene reclamada con el lease vigente: nadie más la reclama, y «Consultar» de una persona no la
    /// reprograma, porque eso le quitaría el reclamo a la copia que está subiendo o publicando el Flow.
    /// </summary>
    public bool IsLeasedAt(DateTime nowUtc) =>
        Status == FormPublicationWorkStatus.Running && LeaseExpiresAtUtc > nowUtc;

    // En milisegundos: el vencimiento vuelve igual de la base (microsegundos) y sirve de testigo al renovar.
    private static DateTime LeaseEnd(DateTime nowUtc, TimeSpan leaseDuration)
    {
        var ticks = nowUtc.Add(leaseDuration).Ticks;
        return new DateTime(ticks - (ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
    }

    /// <summary>Programa la próxima consulta con espera creciente (15 s, el doble cada vez, hasta 15 min, §6.4).</summary>
    public void ScheduleNextCheck(DateTime nowUtc, DateTime? explicitNextCheckAtUtc = null)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (explicitNextCheckAtUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("UTC timestamp required.", nameof(explicitNextCheckAtUtc));

        Attempts = checked(Attempts + 1);
        Status = FormPublicationWorkStatus.Pending;
        LeaseExpiresAtUtc = null;
        NextCheckAtUtc = explicitNextCheckAtUtc ?? nowUtc.Add(NextDelay(Attempts));
    }

    public static TimeSpan NextDelay(int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        var shift = Math.Min(attempt - 1, 10);
        var seconds = InitialRetryDelay.TotalSeconds * (1 << shift);
        return seconds >= MaxRetryDelay.TotalSeconds ? MaxRetryDelay : TimeSpan.FromSeconds(seconds);
    }

    public void Complete()
    {
        Status = FormPublicationWorkStatus.Completed;
        LeaseExpiresAtUtc = null;
        NextCheckAtUtc = null;
    }

    public void Fail()
    {
        Status = FormPublicationWorkStatus.Failed;
        LeaseExpiresAtUtc = null;
        NextCheckAtUtc = null;
    }
}

/// <summary>Estado técnico del descubrimiento de una publicación en <c>platform.FormPublicationWorks</c>.</summary>
public enum FormPublicationWorkStatus
{
    Pending,
    Running,
    Completed,
    Failed,
}
