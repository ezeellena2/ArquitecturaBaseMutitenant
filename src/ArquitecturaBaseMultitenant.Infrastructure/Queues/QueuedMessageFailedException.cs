namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Excepción saneada que se propaga a Wolverine cuando un consumidor de <c>IQueuedMessage</c> falla o cuando vence la
/// espera de un tipo desconocido: conserva solo la identidad estable y el tipo de la falla, sin el mensaje original ni
/// <see cref="Exception.InnerException"/>, para no guardar datos personales en <c>messaging</c> (ADR 0076 §4 y §8).
/// </summary>
public sealed class QueuedMessageFailedException : Exception
{
    public QueuedMessageFailedException()
    {
    }

    public QueuedMessageFailedException(string message)
        : base(message)
    {
    }

    public QueuedMessageFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public QueuedMessageFailedException(string messageIdentity, string exceptionType, bool isPermanentFailure = false)
        : base($"Queued message '{messageIdentity}' failed with {exceptionType}.")
    {
        MessageIdentity = messageIdentity;
        ExceptionType = exceptionType;
        IsPermanentFailure = isPermanentFailure;
    }

    public string? MessageIdentity { get; }

    public string? ExceptionType { get; }

    public bool IsPermanentFailure { get; }
}
