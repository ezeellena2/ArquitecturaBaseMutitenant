using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>Concurrencia y esperas de RabbitMQ ante un llavero pendiente o un contrato de otra versión.</summary>
public sealed class QueueOptions : IValidatableObject
{
    public const string SectionName = "Queues";

    /// <summary>Mensajes procesados en paralelo por copia en la cola general <c>work</c> (KAN-398).</summary>
    [Range(1, 64)]
    public int WorkParallelMessages { get; init; } = 4;

    /// <summary>Permite producir borrados sin consumir la cola de archivos en esta copia.</summary>
    public bool FileWorkerEnabled { get; init; } = true;

    [Range(1, 300)]
    public int KeyRingRetrySeconds { get; init; } = 30;

    [Range(1, 3600)]
    public int UnknownMessageRetrySeconds { get; init; } = 300;

    [Range(1, 86400)]
    public int UnknownMessageMaxAgeSeconds { get; init; } = 3600;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UnknownMessageMaxAgeSeconds < UnknownMessageRetrySeconds)
        {
            yield return new ValidationResult(
                "UnknownMessageMaxAgeSeconds must be greater than or equal to UnknownMessageRetrySeconds.",
                [nameof(UnknownMessageMaxAgeSeconds)]);
        }
    }
}
