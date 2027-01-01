using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Vincula la operación a una sola cuenta autorizada. No reserva fondos ni busca otra clave si falla.</summary>
internal static class OpenRouterUsagePolicy
{
    internal static Result<OpenRouterUsageBinding> Resolve(OpenRouterUsageRequest request, OpenRouterUsageScope current)
    {
        if (!current.OperationAllowed || !current.ChannelAllowed || !current.OwnerAllowed
            || !ValidActor(current.Actor) || request != current.Allowed
            || string.IsNullOrWhiteSpace(request.Purpose) || string.IsNullOrWhiteSpace(request.Model))
            return AccessErrors.Wrong;

        var organization = current.Actor.OrganizationId;
        var account = new OpenRouterUsageAccount(organization, request.Owner);
        if (current.Connection is not { CanInfer: true, Version: > 0 } connection || connection.Id == Guid.Empty
            || !MatchesOwner(account, connection) || !ValidClassification(request, account, connection.Id)
            || current.Limits is not { DailyQuotaAvailable: true, BudgetAvailable: true, Version: > 0 } limits
            || limits.Account != account || limits.UserId != current.Actor.UserId)
            return AccessErrors.Wrong;

        return new OpenRouterUsageBinding(current.Actor, request, account, connection.Id, connection.Version, limits.Version);
    }

    /// <summary>Releer antes de llamar, reintentar y entregar. Una autorización nueva no sustituye a la original.</summary>
    internal static Result Revalidate(OpenRouterUsageBinding binding, OpenRouterUsageScope current)
    {
        var resolved = Resolve(binding.Request, current);
        return resolved.IsSuccess && resolved.Value == binding ? Result.Success() : AccessErrors.Wrong;
    }

    internal static bool ValidClassification(OpenRouterUsageRequest request, OpenRouterUsageAccount account, Guid connectionId)
    {
        if (request.Purpose != PlatformClassificationAuthorization.Purpose) return request.Classification is null;
        return request.Owner == OpenRouterOwner.Platform && account is { Owner: OpenRouterOwner.Platform, OrganizationId: null }
            && connectionId == PlatformOpenRouterConnection.SingletonId
            && request.Classification is { MonthlyClassificationBudget.Amount: > 0, DailyClassificationBudget.Amount: > 0 } grant
            && grant.MonthlyClassificationBudget.Currency.Equals(grant.DailyClassificationBudget.Currency)
            && grant.OrganizationId != Guid.Empty && grant.RequestId != Guid.Empty && grant.AuthorizationId != Guid.Empty;
    }

    private static bool ValidActor(OpenRouterUsageActor actor) =>
        actor.UserId != Guid.Empty && !string.IsNullOrWhiteSpace(actor.Channel) && actor.Access switch
        {
            Access.Business => actor.OrganizationId is { } organization && organization != Guid.Empty
                && actor.PeriodId is { } period && period != Guid.Empty,
            Access.Platform => actor.OrganizationId is null && actor.PeriodId is null,
            _ => false,
        };

    private static bool MatchesOwner(OpenRouterUsageAccount account, OpenRouterUsageConnection connection) =>
        account.Owner switch
        {
            OpenRouterOwner.Organization => account.OrganizationId is not null && connection.OrganizationId == account.OrganizationId,
            OpenRouterOwner.Platform => connection.OrganizationId is null,
            _ => false,
        };
}
