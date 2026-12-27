using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>Los canales por los que se puede descubrir o ejecutar una capacidad del catálogo.</summary>
public enum CapabilityChannel
{
    /// <summary>El chat del Asistente en el Inicio y el panel desde el ícono de cada pantalla.</summary>
    [JsonStringEnumMemberName("assistant")] Assistant,
    /// <summary>Consultas y botones confirmables desde WhatsApp con cuenta vinculada y permitida.</summary>
    [JsonStringEnumMemberName("whatsapp")] WhatsApp,
    /// <summary>El servidor MCP externo autenticado con credencial.</summary>
    [JsonStringEnumMemberName("mcp")] Mcp,
}
