namespace ArquitecturaBaseMultitenant.Domain.Auditing;

/// <summary>
/// Por dónde llegó un cambio que no se guardó desde la pantalla. Lo acredita el servidor al guardar; sin canal, el cambio se hizo en la
/// aplicación, lo hizo el sistema o es anterior a este dato.
/// </summary>
public enum AuditChannel
{
    /// <summary>La persona lo confirmó desde su WhatsApp vinculado.</summary>
    WhatsApp,
    /// <summary>Lo guardó una credencial por el servidor MCP.</summary>
    Mcp,
}
