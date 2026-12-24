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
    ITenantContext tenant, AssistantConnectionPolicy connection, ModuleLimitResolver limits, IOptions<AssistantOptions> options,
    AssistantAuthoringModelPolicy authoring)
{
    internal Task<Result<AssistantChannelModel>> ResolveAsync(CancellationToken ct) =>
        ResolveCoreAsync(options.Value.Channel.ProviderModelId, false, ct);

    internal Task<Result<AssistantChannelModel>> ResolveDocumentAsync(CancellationToken ct) =>
        ResolveCoreAsync(options.Value.Documents.ProviderModelId, false, ct, documents: true);

    internal Task<Result<AssistantChannelModel>> ResolveAuthoringAsync(CancellationToken ct) =>
        ResolveCoreAsync(options.Value.Channel.ProviderModelId, true, ct);

    private async Task<Result<AssistantChannelModel>> ResolveCoreAsync(string? modelId, bool offersAuthoring, CancellationToken ct, bool documents = false)
    {
        var operational = await authoring.ReadOperationsAsync(ct);
        // Hasta el primer guardado de Funcionamiento, una tarea sin modelo de arranque sigue apagada: instalar no gasta.
        if (operational is not { HasStoredPolicy: true } && string.IsNullOrWhiteSpace(modelId)) return ConversationAgentErrors.Unavailable;
        var platform = await settings.FindPlatformAsync(ct);
        var organization = await settings.FindOrganizationAsync(ct);
        var mode = organization?.Mode ?? AssistantMode.PlatformKey;
        var own = mode == AssistantMode.OwnKey;
        var tenantId = tenant.RequiredTenantId;
        if (own && !await CanUseOwnKeyAsync(tenantId, ct)) return ConversationAgentErrors.Unavailable;

        var selectedId = SelectModelId(operational, documents);
        var model = await FindModelAsync(operational, modelId, selectedId ?? organization?.ModelId ?? platform.DefaultModelId, ct);
        var effort = organization?.Effort ?? platform.Effort;
        if (model is null || !Compatible(model, effort, offersAuthoring, operational)
            || !own && !AssistantAuthoringModelPolicy.IsAllowedTask(model.Id, platform.AllowedModelIds, operational, selectedId, task: true))
            return ConversationAgentErrors.Unavailable;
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
            own ? organization!.Version : platform.Version, dailyLimit, offersAuthoring);
    }

    private async Task<bool> CanUseOwnKeyAsync(Guid tenantId, CancellationToken ct) =>
        (await settings.FindPolicyAsync(tenantId, ct)).AllowOwnKey
        && (await owners.ListActiveVerifiedEmailRecipientsAsync(tenantId, ct)).Count > 0;

    /// <summary>Con Funcionamiento guardado manda el id elegido o heredado; hasta entonces, el modelo de arranque.</summary>
    private async Task<AssistantModelPriceResponse?> FindModelAsync(AssistantOperationsResponse? policy, string? startupModelId, Guid effectiveModelId,
        CancellationToken ct) => (await models.ListAllAsync(ct)).SingleOrDefault(value => value.Provider == AssistantProvider.Anthropic && value.IsActive
            && (policy is { HasStoredPolicy: true } ? value.Id == effectiveModelId : value.ProviderModelId == startupModelId));

    private static Guid? SelectModelId(AssistantOperationsResponse? policy, bool documents) =>
        documents ? policy?.DocumentModelId : policy?.ChannelModelId;

    private bool Compatible(AssistantModelPriceResponse model, AssistantEffort effort, bool offersAuthoring, AssistantOperationsResponse? policy) =>
        offersAuthoring ? authoring.IsQualifiedTask(model, effort, policy, channel: true)
            : AssistantModelCompatibilityPolicy.Supports(model, effort);
}
