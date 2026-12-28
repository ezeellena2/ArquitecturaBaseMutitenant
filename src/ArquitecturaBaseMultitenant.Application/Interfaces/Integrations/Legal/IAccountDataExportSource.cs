using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Escribe las secciones propias de la cuenta dentro del objeto JSON abierto por el consumidor global.
/// Cada fuente entra solo al espacio Personal de esa cuenta, escribe por tandas y deja abierto el destino.
/// </summary>
public interface IAccountDataExportSource
{
    Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct);
}
