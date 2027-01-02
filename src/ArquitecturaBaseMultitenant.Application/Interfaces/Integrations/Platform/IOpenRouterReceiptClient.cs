namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Costo definitivo que informa la cuenta de OpenRouter para una generación. Nunca lee ni devuelve su contenido.</summary>
public interface IOpenRouterReceiptClient
{
    /// <summary>Null si todavía no está disponible o no se puede acreditar que corresponde a esa generación.</summary>
    Task<decimal?> FindCostAsync(string apiKey, string generationId, CancellationToken ct);
}
