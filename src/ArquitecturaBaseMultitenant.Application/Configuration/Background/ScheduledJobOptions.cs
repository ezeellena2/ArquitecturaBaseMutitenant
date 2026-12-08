using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Cantidad de workers e intervalos del programador de trabajos recurrentes sobre PostgreSQL (ADR 0076 §6).
/// </summary>
public sealed class ScheduledJobOptions : IValidatableObject
{
    public const string SectionName = "ScheduledJobs";

    [Range(1, 10)]
    public int WorkerCount { get; init; } = 2;

    [Range(1, 300)]
    public int QueuePollSeconds { get; init; } = 30;

    [Range(1, 300)]
    public int SchedulePollSeconds { get; init; } = 15;

    [Range(5, 300)]
    public int HeartbeatSeconds { get; init; } = 30;

    [Range(5, 300)]
    public int CancellationCheckSeconds { get; init; } = 30;

    [Range(30, 3600)]
    public int ServerTimeoutSeconds { get; init; } = 300;

    /// <summary>Cuánto queda visible en Hangfire una corrida fallida antes de que venza sola (tablero de solo lectura, ADR 0076 §5 y §7).</summary>
    [Range(1, 90)]
    public int FailedRetentionDays { get; init; } = 14;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ServerTimeoutSeconds <= HeartbeatSeconds)
        {
            yield return new ValidationResult(
                "ServerTimeoutSeconds must be greater than HeartbeatSeconds.",
                [nameof(ServerTimeoutSeconds)]);
        }
    }
}
