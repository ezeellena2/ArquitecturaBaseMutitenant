using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Comprueba una clave de inferencia sin generar contenido, consultar otros titulares ni devolver el cuerpo.</summary>
public interface IOpenRouterAccountClient
{
    Task<OpenRouterKeyValidity?> CheckAsync(string apiKey, CancellationToken ct);
}
