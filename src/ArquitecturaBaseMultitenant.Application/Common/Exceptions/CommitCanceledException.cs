namespace ArquitecturaBaseMultitenant.Application.Common.Exceptions;

/// <summary>
/// Se canceló cuando ya se le había pedido el commit a la base, que no llegó a contestar: pudo haber quedado guardado. Es una
/// cancelación más para quien llama; quien libera una clave para el reintento la distingue con <see cref="DatabaseFailure.IsRolledBack"/>.
/// </summary>
public sealed class CommitCanceledException : OperationCanceledException
{
    public CommitCanceledException()
    {
    }

    public CommitCanceledException(string message)
        : base(message)
    {
    }

    public CommitCanceledException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CommitCanceledException(string message, Exception innerException, CancellationToken token)
        : base(message, innerException, token)
    {
    }
}
