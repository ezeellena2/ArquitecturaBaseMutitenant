namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Una lectura larga, en varias consultas, que tiene que ver una sola foto de la base (KAN-303): exportar de a tandas sin que un
/// borrado o un reordenamiento a mitad de camino saltee o repita filas. Abre una transacción <c>READ ONLY</c> en
/// <c>REPEATABLE READ</c> que siempre se deshace: no escribe ni bloquea a quien edita. No va dentro de
/// <see cref="IUnitOfWork.ExecuteInTransactionAsync{TResult}"/>, ni al revés.
/// </summary>
public interface IReadSnapshot
{
    Task<TResult> RunAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken);
}
