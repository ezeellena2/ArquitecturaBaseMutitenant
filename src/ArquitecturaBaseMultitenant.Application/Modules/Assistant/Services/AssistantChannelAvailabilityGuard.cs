using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Dice si un bot puede contestar por un canal y cuánto le queda a la persona hoy, antes de gastar una consulta en alguien que no va a tener
/// respuesta.
/// </summary>
internal sealed class AssistantChannelAvailabilityGuard(AssistantChannelContextResolver context, AssistantChannelModelPolicy models,
    AssistantLimitGuard limits, IAssistantFinanceReader finance, AssistantQuotaDayResolver days, ICurrentUser user,
    ITenantContext tenant, TimeProvider clock)
{
    internal async Task<Result> CheckAsync(ConversationAgentConfig config, StructuredConversationInbox inbox, CancellationToken ct)
    {
        if (config.Profile is null || ConversationCasePolicy.LimitsFor(config, inbox).AllowedActions is { Count: 0 })
            return AssistantErrors.ChannelUnavailable;
        var place = await context.ReadAsync(ct);
        if (place is null) return AssistantErrors.ChannelUnavailable;
        var model = await models.ResolveAsync(ct);
        if (model.IsFailure) return AssistantErrors.ChannelUnavailable;
        var monthly = await limits.CheckChannelMonthAsync(model.Value, place.TimeZoneId, false, ct);
        return monthly.IsFailure ? AssistantErrors.ChannelUnavailable : Result.Success();
    }

    internal async Task<ConversationQuotaResponse?> ReadQuotaAsync(CancellationToken ct)
    {
        if (user.UserId is not { } userId || user.Access != Access.Business) return null;
        var place = await context.ReadAsync(ct);
        if (place is null) return null;
        var model = await models.ResolveAsync(ct);
        if (model.IsFailure) return null;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var day = days.Of(tenant.RequiredTenantId, nowUtc, place.TimeZoneId);
        var usage = days.Tally(day, await finance.ListDailyQuotaAsync(userId, day.OrganizationId, model.Value.Binding.Mode, day.Day, nowUtc, ct),
            model.Value.DailyLimit, nowUtc);
        var monthly = await limits.CheckChannelMonthAsync(model.Value, day.TimeZoneId, true, ct);
        return new(usage.ConsumedQueries + usage.ReservedQueries, model.Value.DailyLimit, usage.ResetAtUtc, day.TimeZoneId, monthly.IsFailure);
    }
}
