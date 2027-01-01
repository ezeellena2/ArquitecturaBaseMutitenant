namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Proyección autorizada del origen. Tras la baja puede quedar solo la revisión para conciliar.</summary>
public sealed record PlatformClassificationOrigin(uint Revision, OpenRouterUsageScope? Current,
    OpenRouterTariffReading? Tariff, bool CanReconcile)
{
    public override string ToString() => nameof(PlatformClassificationOrigin);
}
