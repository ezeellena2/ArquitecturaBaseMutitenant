namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Intento del servidor para una operación concreta. El vínculo no identifica por sí solo una reserva.</summary>
internal sealed record OpenRouterUsageAttempt(Guid OperationId, Guid AttemptId, OpenRouterUsageBinding Binding)
{
    public override string ToString() => nameof(OpenRouterUsageAttempt);
}

/// <summary>Se abre antes de tomar. El envío exige una toma sin cargo y la entrega también admite el cargo conciliado.</summary>
internal enum OpenRouterUsagePhase { Unspecified, Dispatch, Delivery, Send }

/// <summary>
/// Evidencia vigente de la operación leída por el servidor. Cada cobertura corresponde a lo ya reservado,
/// independientemente de las unidades libres para nuevas solicitudes. La falta de evidencia deniega el uso.
/// </summary>
internal sealed record OpenRouterUsageReservation(Guid OperationId, OpenRouterUsageBinding Binding,
    Guid? ClaimedAttemptId, DateTime ExpiresAtUtc, bool CoversDailyQuota, bool CoversBudget)
{
    public override string ToString() => nameof(OpenRouterUsageReservation);
}
