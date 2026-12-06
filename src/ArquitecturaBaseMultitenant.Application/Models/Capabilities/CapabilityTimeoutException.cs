namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Una sentencia del alcance de solo lectura pasó su <c>statement_timeout</c>. La lanza <c>CapabilityReadOnlyScope</c> y la
/// traduce <c>CapabilityInvoker</c> a <c>Reports.Query.Timeout</c>: no es un bug, pero tampoco una regla de negocio que se
/// pueda decidir antes de correr la consulta.
/// </summary>
public sealed class CapabilityTimeoutException : Exception
{
    public CapabilityTimeoutException() : base("A capability statement exceeded its statement timeout.") { }
    public CapabilityTimeoutException(string message) : base(message) { }
    public CapabilityTimeoutException(string message, Exception innerException) : base(message, innerException) { }
}
