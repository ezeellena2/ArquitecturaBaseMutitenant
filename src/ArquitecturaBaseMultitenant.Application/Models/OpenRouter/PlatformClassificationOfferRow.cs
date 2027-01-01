namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Autorización del servidor para una revisión exacta y la conciliación independiente de su entrega.</summary>
public sealed record PlatformClassificationOfferRow(int Revision, OpenRouterUsageScope Scope,
    OpenRouterTariffReading Tariff, bool CanReconcile)
{
    public override string ToString() => nameof(PlatformClassificationOfferRow);
}

/// <summary>Evidencia contable independiente del importe declarado en la respuesta de texto.</summary>
public sealed record PlatformClassificationReceiptRow(OpenRouterReceiptReading Reading)
{
    public override string ToString() => nameof(PlatformClassificationReceiptRow);
}
