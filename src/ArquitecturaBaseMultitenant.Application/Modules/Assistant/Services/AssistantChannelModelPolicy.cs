using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelModelPolicy(IAssistantSettingsReader settings, IAssistantModelReader models, ITenantAdminReader owners,
    ITenantContext tenant, AssistantConnectionPolicy connection, ModuleLimitResolver limits, IOptions<AssistantOptions> options)
{
    internal async Task<Result<AssistantChannelModel>> ResolveAsync(CancellationToken ct)
    {
        var modelId = options.Value.Channel.ProviderModelId;
        if (string.IsNullOrWhiteSpace(modelId)) return ConversationAgentErrors.Unavailable;
        var platform = await settings.FindPlatformAsync(ct);
        var organization = await settings.FindOrganizationAsync(ct);
        var mode = organization?.Mode ?? AssistantMode.PlatformKey;
        var own = mode == AssistantMode.OwnKey;
        var tenantId = tenant.RequiredTenantId;
        if (own && (!(await settings.FindPolicyAsync(tenantId, ct)).AllowOwnKey
            || (await owners.ListActiveVerifiedEmailRecipientsAsync(tenantId, ct)).Count == 0))
            return ConversationAgentErrors.Unavailable;

        var model = (await models.ListAllAsync(ct)).SingleOrDefault(value =>
            value.Provider == AssistantProvider.Anthropic && value.ProviderModelId == modelId && value.IsActive);
        var effort = organization?.Effort ?? platform.Effort;
        if (model is null || !AssistantModelCompatibilityPolicy.Supports(model, effort)
            || (!own && !platform.AllowedModelIds.Contains(model.Id))) return ConversationAgentErrors.Unavailable;
        if (!(own ? organization!.HasKey : platform.HasKey)) return ConversationAgentErrors.Unavailable;
        if (await connection.IsUnsupportedAsync(own ? organization!.ModelId : platform.DefaultModelId, ct))
            return AssistantErrors.ProviderUnsupportedProvider;

        var budget = own ? organization!.MonthlyBudget
            : (await limits.ResolveAsync(AssistantModuleLimitContributor.MonthlyBudgetKey, tenantId, ct)).Amount;
        if (budget is null) return ConversationAgentErrors.Unavailable;
        var dailyLimit = own ? organization!.DailyMessageLimit
            : (await limits.ResolveAsync(AssistantModuleLimitContributor.DailyMessagesKey, tenantId, ct)).Effective(null);
        return new AssistantChannelModel(new AssistantChatBinding(mode, model.Id, model.ProviderModelId, effort),
            AssistantPriceSnapshotBuilder.Build(model, AssistantModelReferenceBuilder.Build(model)), budget,
            own ? organization!.Version : platform.Version, dailyLimit);
    }
}
