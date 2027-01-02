using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>
/// Ruta y precios máximos por millón de tokens que admite la instalación. El proveedor recibe los mismos máximos:
/// si cobra más, no atiende. Así la reserva cubre siempre el cargo.
/// </summary>
public sealed record OpenRouterClassificationTariff(OpenRouterClassificationRoute Route, int MaxPromptTokens,
    decimal PromptPerMillion, decimal CompletionPerMillion)
{
    private const decimal Million = 1_000_000m;

    internal Money Maximum(CurrencyCode currency) =>
        new((MaxPromptTokens * PromptPerMillion + Route.MaxTokens * CompletionPerMillion) / Million, currency);

    public override string ToString() => nameof(OpenRouterClassificationTariff);
}
