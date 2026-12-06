namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Lo que devuelve una lectura del catálogo: un dato tipado por capacidad, que cada canal serializa a su manera (el turno del
/// Asistente, el resultado del MCP). Nunca lleva más de lo que la pantalla equivalente muestra a quien llama.
/// </summary>
public abstract record CapabilityData;
