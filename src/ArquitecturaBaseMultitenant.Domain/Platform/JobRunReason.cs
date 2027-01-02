using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Motivos cerrados del historial. Una copia impedida de ejecutar puede derivar cuentas a otra por la cola.</summary>
public enum JobRunReason
{
    [JsonStringEnumMemberName("alreadyRunning")] AlreadyRunning,
    [JsonStringEnumMemberName("processingDisabled")] ProcessingDisabled,
    [JsonStringEnumMemberName("keyRingMismatch")] KeyRingMismatch,
    [JsonStringEnumMemberName("handOverFailed")] HandOverFailed,
    [JsonStringEnumMemberName("scopesFailed")] ScopesFailed,
    [JsonStringEnumMemberName("timeBudgetExhausted")] TimeBudgetExhausted,
    [JsonStringEnumMemberName("interrupted")] Interrupted,
    [JsonStringEnumMemberName("executionFailed")] ExecutionFailed,
    [JsonStringEnumMemberName("notStarted")] NotStarted,
    [JsonStringEnumMemberName("notDue")] NotDue,
    [JsonStringEnumMemberName("paused")] Paused,
    [JsonStringEnumMemberName("turnedOff")] TurnedOff,
    [JsonStringEnumMemberName("requestExpired")] RequestExpired,
    [JsonStringEnumMemberName("requesterNotAllowed")] RequesterNotAllowed,
}

/// <summary>Permite distinguir lo previsto por el calendario de una corrida pedida por un operador.</summary>
public enum JobRunOrigin
{
    [JsonStringEnumMemberName("scheduled")] Scheduled,
    [JsonStringEnumMemberName("manual")] Manual,
}
