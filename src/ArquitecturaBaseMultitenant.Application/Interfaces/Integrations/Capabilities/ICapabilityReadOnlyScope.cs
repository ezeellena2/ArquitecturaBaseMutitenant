namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// El alcance de solo lectura de las capacidades (ADR 0068 §5, subido al núcleo por la ADR 0074): un alcance de DI propio donde
/// corren las lecturas, los reportes y las fuentes de las acciones de cualquier canal. Entra con la organización y la persona
/// de quien llama, nunca con <c>ITenantScope.Enter</c>; abre una transacción de PostgreSQL <c>READ ONLY</c> con
/// <c>SET LOCAL statement_timeout</c> y se descarta al terminar. Una escritura adentro falla.
/// </summary>
public interface ICapabilityReadOnlyScope
{
    /// <summary>Resuelve <typeparamref name="TService"/> en un alcance de solo lectura nuevo y corre <paramref name="work"/> con él.</summary>
    Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
        where TService : notnull;

    /// <summary>
    /// Si <paramref name="exception"/> es una sentencia que pasó el <c>statement_timeout</c> del alcance: la usa quien ejecuta
    /// dentro de un alcance que abrió otro (el turno, la tarjeta o la descarga del reporte), para responder el error y no la excepción.
    /// </summary>
    bool IsStatementTimeout(Exception exception);
}
