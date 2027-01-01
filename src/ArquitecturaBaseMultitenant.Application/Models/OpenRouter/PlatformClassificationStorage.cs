namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>El vínculo original se conserva al retirar el uso. El permiso contable solo permite conciliarlo.</summary>
internal sealed record PlatformClassificationStorage(OpenRouterUsageBinding Binding, OpenRouterUsageLedger Ledger,
    bool CanReconcile)
{
    public override string ToString() => nameof(PlatformClassificationStorage);
}

/// <summary>El cargo reemplaza la retención del presupuesto sin volver a ocupar el cupo del actor.</summary>
internal enum PlatformClassificationQuota { Unchanged, Hold, Release }
