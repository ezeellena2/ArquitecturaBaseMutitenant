using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;

namespace ArquitecturaBaseMultitenant.Api.RequestContext;

/// <summary>
/// Amplía el tiempo máximo de cada sentencia del pedido al de las planillas enteras (KAN-725,
/// <c>Database:Timeouts:LongRequestStatementSeconds</c>). Va solo en exportaciones e importaciones por planilla, con su propio
/// tope de filas; un listado nunca lo lleva.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class LongRunningStatementsAttribute : Attribute, ILongRunningStatementsMetadata;
