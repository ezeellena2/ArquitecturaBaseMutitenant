namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;

/// <summary>
/// Metadato de una ruta cuyas sentencias pueden pasar el tope común de un pedido porque leen o escriben una planilla entera
/// (KAN-725). La conexión de ese pedido usa <c>DatabaseTimeoutOptions.LongRequestStatementSeconds</c>. Lo pone el atributo
/// <c>[LongRunningStatements]</c> de la Api y lo lee la persistencia al abrir la conexión.
/// </summary>
public interface ILongRunningStatementsMetadata;
