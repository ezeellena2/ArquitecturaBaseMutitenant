using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Un solo intento en la conexión de OpenRouter de Plataforma autorizada para esta operación.
/// Separa instrucciones y contenido no confiable. Sin reintentos ni cambio de conexión.
/// Devuelve solo el texto final completo o null si la respuesta fue rechazada o incompleta.
/// </summary>
internal interface IPlatformClassificationTransport
{
    Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson,
        CancellationToken ct);
}
