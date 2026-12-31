namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>Intento del servidor para una operación concreta. El vínculo no identifica por sí solo una reserva.</summary>
internal sealed record OpenRouterUsageAttempt(Guid OperationId, Guid AttemptId, OpenRouterUsageBinding Binding)
{
    public override string ToString() => nameof(OpenRouterUsageAttempt);
}

/// <summary>El despacho se autoriza antes de la toma exclusiva. La entrega exige que ese intento la haya obtenido.</summary>
internal enum OpenRouterUsagePhase { Unspecified, Dispatch, Delivery }

/// <summary>
/// Evidencia vigente de la operación leída por el servidor. Cada cobertura corresponde a lo ya reservado,
/// independientemente de las unidades libres para nuevas solicitudes. La falta de evidencia deniega el uso.
/// </summary>
internal sealed record OpenRouterUsageReservation(Guid OperationId, OpenRouterUsageBinding Binding,
    Guid? ClaimedAttemptId, DateTime ExpiresAtUtc, bool CoversDailyQuota, bool CoversBudget)
{
    public override string ToString() => nameof(OpenRouterUsageReservation);
}
