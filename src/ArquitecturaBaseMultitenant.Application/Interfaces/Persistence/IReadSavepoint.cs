namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Aísla el fallo de una lectura opcional dentro de la transacción de quien consulta.</summary>
public interface IReadSavepoint
{
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken);
}
