using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Autoriza el paso solicitado con la reserva vigente. No toma la reserva ni acredita el despacho.</summary>
internal static class OpenRouterReservedUsagePolicy
{
    internal static Result Revalidate(OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase,
        OpenRouterUsageScope? current, OpenRouterUsageReservation? reservation, DateTime nowUtc)
    {
        if (attempt.OperationId == Guid.Empty || attempt.AttemptId == Guid.Empty
            || current?.Limits is not { } limits || reservation is null
            || reservation.OperationId != attempt.OperationId || reservation.Binding != attempt.Binding
            || nowUtc.Kind != DateTimeKind.Utc || reservation.ExpiresAtUtc.Kind != DateTimeKind.Utc
            || reservation.ExpiresAtUtc <= nowUtc)
            return AccessErrors.Wrong;

        var allowed = phase switch
        {
            OpenRouterUsagePhase.Dispatch => reservation.ClaimedAttemptId is null,
            OpenRouterUsagePhase.Send or OpenRouterUsagePhase.Delivery => reservation.ClaimedAttemptId == attempt.AttemptId,
            _ => false,
        };
        if (!allowed) return AccessErrors.Wrong;

        // Para esta operación, la disponibilidad proviene exclusivamente de su cobertura vigente.
        // La cuenta, el usuario y la versión de los límites siguen siendo los de la lectura actual.
        var covered = limits with
        {
            DailyQuotaAvailable = reservation.CoversDailyQuota,
            BudgetAvailable = reservation.CoversBudget,
        };
        return OpenRouterUsagePolicy.Revalidate(attempt.Binding, current with { Limits = covered });
    }
}
