using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>Modo de carga del código generado para los adaptadores de colas (ADR 0076 §9).</summary>
public enum QueueCodeGenerationMode
{
    Static = 0,
    Dynamic = 1,
}

/// <summary>
/// Intervalos de sondeo de respaldo, durabilidad, recuperación de outbox y convivencia de versiones de las colas
/// sobre PostgreSQL (ADR 0076 §3, §4, §6, §8 y §9).
/// </summary>
public sealed class QueueOptions : IValidatableObject
{
    public const string SectionName = "Queues";

    public QueueCodeGenerationMode TypeLoadMode { get; init; } = QueueCodeGenerationMode.Static;

    /// <summary>Mensajes procesados en paralelo por copia en la cola general <c>work</c> (KAN-398).</summary>
    [Range(1, 64)]
    public int WorkParallelMessages { get; init; } = 4;

    [Range(1, 300)]
    public int FallbackPollSeconds { get; init; } = 30;

    [Range(1, 60)]
    public int ScheduledPollSeconds { get; init; } = 5;

    [Range(5, 600)]
    public int MetricsUpdateSeconds { get; init; } = 60;

    [Range(5, 300)]
    public int HealthCheckPollSeconds { get; init; } = 30;

    [Range(5, 300)]
    public int OrphanedSweepSeconds { get; init; } = 30;

    [Range(1, 3600)]
    public int OutboxStaleSeconds { get; init; } = 60;

    [Range(1, 60)]
    public int PostCommitFlushTimeoutSeconds { get; init; } = 10;

    [Range(1, 300)]
    public int KeyRingRetrySeconds { get; init; } = 30;

    [Range(1, 3600)]
    public int UnknownMessageRetrySeconds { get; init; } = 300;

    /// <summary>
    /// Cuántas veces una copia que no consume un mensaje de la cola compartida (su interruptor apagado, por ejemplo
    /// <c>Messaging:Outbox:DrainInBackground=false</c>) lo devuelve a la cola para otra copia antes de soltarlo; lo que no llega a
    /// una copia que consume lo despierta el rescate por minuto.
    /// </summary>
    [Range(0, 64)]
    public int CopySwitchHandBacks { get; init; } = 8;

    [Range(1, 86400)]
    public int UnknownMessageMaxAgeSeconds { get; init; } = 3600;

    /// <summary>Cuánto queda un mensaje en la cola de muertos antes de que Wolverine lo borre solo.</summary>
    [Range(1, 90)]
    public int DeadLetterRetentionDays { get; init; } = 14;

    /// <summary>Ventana de fallas recientes que degrada la salud de la cola de muertos.</summary>
    [Range(1, 90 * 24 * 60)]
    public int DeadLetterHealthWindowMinutes { get; init; } = 15;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enum.IsDefined(TypeLoadMode))
        {
            yield return new ValidationResult(
                "TypeLoadMode must be a defined QueueCodeGenerationMode value.",
                [nameof(TypeLoadMode)]);
        }

        if (UnknownMessageMaxAgeSeconds < UnknownMessageRetrySeconds)
        {
            yield return new ValidationResult(
                "UnknownMessageMaxAgeSeconds must be greater than or equal to UnknownMessageRetrySeconds.",
                [nameof(UnknownMessageMaxAgeSeconds)]);
        }
    }
}
