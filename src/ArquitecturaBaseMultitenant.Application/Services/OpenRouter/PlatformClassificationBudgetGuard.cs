using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Una toma por alta, incluso si dos copias reciben el mismo pedido. La entrega nunca vuelve a reservar.</summary>
internal sealed class PlatformClassificationBudgetGuard(IPlatformClassificationReader reader, IOpenRouterUsageService usage,
    PlatformOpenRouterConnectionResolver connection, OpenRouterReservedUsageGuard guard) : IPlatformClassificationBudget
{
    public async Task<RequestClassificationPermit?> TryClaimAsync(Guid organizationId, Guid requestId,
        Guid authorizationId, CancellationToken ct)
    {
        var attempt = await FindAsync(organizationId, requestId, authorizationId, ct);
        if (attempt is null || (await usage.ReserveAsync(attempt, ct)).IsFailure) return null;

        var opened = await connection.OpenAsync(attempt, ct);
        if (opened.IsFailure || (await usage.ClaimAsync(attempt, opened.Value, ct)).IsFailure) return null;

        return new(attempt, opened.Value, token => IsCurrentAsync(organizationId, requestId, authorizationId,
            attempt, opened.Value, OpenRouterUsagePhase.Send, token), token => usage.ReleaseRejectedAsync(attempt, token));
    }

    public Task<bool> CanDeliverAsync(Guid organizationId, Guid requestId, Guid authorizationId,
        RequestClassificationPermit permit, CancellationToken ct) =>
        permit is { Started: true, Attempt: { } attempt, Opened: { } opened }
            ? IsCurrentAsync(organizationId, requestId, authorizationId, attempt, opened, OpenRouterUsagePhase.Delivery, ct)
            : Task.FromResult(false);

    private async Task<bool> IsCurrentAsync(Guid organizationId, Guid requestId, Guid authorizationId,
        OpenRouterUsageAttempt attempt, OpenRouterUsageConnection opened, OpenRouterUsagePhase phase, CancellationToken ct)
    {
        if (attempt != await FindAsync(organizationId, requestId, authorizationId, ct)
            || !await connection.IsCurrentAsync(opened, ct)) return false;

        return (await guard.RevalidateAsync(attempt, phase, ct)).IsSuccess;
    }

    private async Task<OpenRouterUsageAttempt?> FindAsync(Guid organizationId, Guid requestId, Guid authorizationId,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (organizationId == Guid.Empty || requestId == Guid.Empty || authorizationId == Guid.Empty) return null;
        var binding = (await reader.FindAsync(organizationId, requestId, ct))?.Binding;
        ct.ThrowIfCancellationRequested();
        if (binding?.Request.Classification is not { } grant || grant.OrganizationId != organizationId
            || grant.RequestId != requestId || grant.AuthorizationId != authorizationId
            || !OpenRouterUsagePolicy.ValidClassification(binding.Request, binding.Account, binding.ConnectionId)) return null;

        // El pedido fija la operación. Cambiar la autorización no crea otra oportunidad de enviar.
        return new(requestId, authorizationId, binding);
    }
}
