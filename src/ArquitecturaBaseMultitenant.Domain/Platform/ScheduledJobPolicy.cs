using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Cómo corre un trabajo. Cada uno admite solo los modos que declara en el código.</summary>
public enum ScheduledJobMode
{
    [JsonStringEnumMemberName("automatic")] Automatic,
    [JsonStringEnumMemberName("manual")] Manual,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("disabled")] Disabled,
}

/// <summary>Todos los días, o los días ISO elegidos (lunes 1 a domingo 7), a una hora civil de la zona.</summary>
public sealed record ScheduledJobTimetable(IReadOnlyList<int> Days, TimeOnly TimeOfDay, string TimeZoneId);

/// <summary>
/// El horario que eligió un operador y que manda sobre el del código. Solo existe la fila de un trabajo que alguien cambió. Quién y por qué
/// queda en el evento de seguridad.
/// </summary>
public sealed class ScheduledJobPolicy
{
    /// <summary>La versión que se publica mientras rige el horario del código.</summary>
    public const int InitialRevision = 1;

    /// <summary>Tope de una pausa continua: las limpiezas que la admiten borran textos y ubicaciones de personas.</summary>
    public static readonly TimeSpan MaxPause = TimeSpan.FromDays(7);

    private List<int> _days = [];

    private ScheduledJobPolicy() { }

    public string JobId { get; private set; } = null!;
    public ScheduledJobMode Mode { get; private set; }
    public IReadOnlyList<int> Days => _days.AsReadOnly();
    public TimeOnly TimeOfDay { get; private set; }
    public string TimeZoneId { get; private set; } = null!;
    public DateTime? PausedAtUtc { get; private set; }
    public DateTime? PausedUntilUtc { get; private set; }
    public int Revision { get; private set; } = InitialRevision;

    /// <summary>Un turno anterior a este momento es del horario viejo y no se recupera.</summary>
    public DateTime UpdatedAtUtc { get; private set; }

    public ScheduledJobTimetable Timetable => new(Days, TimeOfDay, TimeZoneId);

    public static ScheduledJobPolicy For(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        return new ScheduledJobPolicy { JobId = jobId };
    }

    /// <summary>El fin de una pausa es futuro y respeta el tope. Editar una pausa vigente no la alarga: el tope cuenta desde que empezó.</summary>
    public bool CanPauseUntil(DateTime untilUtc, DateTime nowUtc) => untilUtc > nowUtc && untilUtc <= PauseStart(nowUtc) + MaxPause;

    public void Change(ScheduledJobMode mode, ScheduledJobTimetable timetable, DateTime? pausedUntilUtc, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(timetable);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        if (mode == ScheduledJobMode.Paused ? pausedUntilUtc is not { } until || !CanPauseUntil(until, nowUtc) : pausedUntilUtc is not null)
            throw new ArgumentException("Only a pause has an end, within its limit.", nameof(pausedUntilUtc));

        PausedAtUtc = mode == ScheduledJobMode.Paused ? PauseStart(nowUtc) : null;
        Mode = mode;
        _days = [.. timetable.Days.Distinct().Order()];
        TimeOfDay = timetable.TimeOfDay;
        TimeZoneId = timetable.TimeZoneId;
        PausedUntilUtc = pausedUntilUtc;
        UpdatedAtUtc = nowUtc;
        Revision++;
    }

    private DateTime PauseStart(DateTime nowUtc) => IsPausedAt(nowUtc) ? PausedAtUtc!.Value : nowUtc;

    public bool IsPausedAt(DateTime nowUtc) => Mode == ScheduledJobMode.Paused && PausedUntilUtc > nowUtc;

    /// <summary>Frenado: tampoco se puede correr a pedido.</summary>
    public bool IsStoppedAt(DateTime nowUtc) => Mode == ScheduledJobMode.Disabled || IsPausedAt(nowUtc);

    /// <summary>Una pausa cumplida vuelve sola al horario guardado.</summary>
    public bool FollowsTimetable => Mode is ScheduledJobMode.Automatic or ScheduledJobMode.Paused;

    /// <summary>Con una pausa, el turno que cae justo en su final ya corre.</summary>
    public DateTime? ResumesAfterUtc => Mode == ScheduledJobMode.Paused ? PausedUntilUtc!.Value.AddTicks(-1) : null;

    /// <summary>Desde cuándo cuentan los turnos: la última corrida, el cambio o el final de la pausa, lo que haya pasado después.</summary>
    public DateTime DueSince(DateTime? lastRunUtc)
    {
        var since = lastRunUtc > UpdatedAtUtc ? lastRunUtc.Value : UpdatedAtUtc;
        return ResumesAfterUtc > since ? ResumesAfterUtc.Value : since;
    }
}
