using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantConfigurationPolicy(IAssistantSettingsReader settings, IAssistantModelReader models,
    ITenantAdminReader owners, ITenantContext tenant, ICurrentUser user, AssistantConnectionPolicy connection,
    ModuleLimitResolver limits, AssistantAuthoringModelPolicy authoring) : IAssistantConfigurationPolicy
{
    public Task<Result<AssistantRuntimeConfiguration>> ResolveAsync(CancellationToken cancellationToken) =>
        ResolveAsync(authoringRequested: false, cancellationToken);

    public Task<Result<AssistantRuntimeConfiguration>> ResolveAuthoringAsync(CancellationToken cancellationToken) =>
        ResolveAsync(authoringRequested: true, cancellationToken);

    private async Task<Result<AssistantRuntimeConfiguration>> ResolveAsync(bool authoringRequested, CancellationToken cancellationToken)
    {
        if (user.UserId is null || user.Access is null) return AssistantErrors.SettingsNotConfigured;
        if (authoringRequested && user.Access != Access.Business) return AssistantErrors.SettingsNotConfigured;
        var platform = await settings.FindPlatformAsync(cancellationToken);
        var organization = user.Access == Access.Business ? await settings.FindOrganizationAsync(cancellationToken) : null;
        var mode = organization?.Mode ?? AssistantMode.PlatformKey;
        if (mode == AssistantMode.OwnKey)
        {
            var id = tenant.RequiredTenantId;
            if (!(await settings.FindPolicyAsync(id, cancellationToken)).AllowOwnKey) return AssistantErrors.SettingsOwnKeyNotAllowed;
            if ((await owners.ListActiveVerifiedEmailRecipientsAsync(id, cancellationToken)).Count == 0) return AssistantErrors.SettingsAlertRecipientRequired;
        }
        var modelId = organization?.ModelId ?? platform.DefaultModelId;
        // 0064 §6: un proveedor guardado que esta versión no conoce pausa la conexión. Con la clave propia, el de esa
        // organización; con la de la plataforma, el del modelo por defecto, que es el de la clave: frena a todas.
        if (await connection.IsUnsupportedAsync(mode == AssistantMode.OwnKey ? modelId : platform.DefaultModelId, cancellationToken))
            return AssistantErrors.ProviderUnsupportedProvider;
        var effort = organization?.Effort ?? platform.Effort;
        var available = await models.ListAllAsync(cancellationToken);
        var operational = await authoring.ReadOperationsAsync(cancellationToken);
        var model = authoringRequested ? available.SingleOrDefault(value => MatchesAuthoring(value, effort, operational, modelId))
            : available.SingleOrDefault(value => value.Id == modelId);
        if (!CanUseModel(model, effort, mode, platform.AllowedModelIds, operational, authoringRequested))
            return AssistantErrors.ModelNotAllowed;
        if (!(mode == AssistantMode.PlatformKey ? platform.HasKey : organization!.HasKey)) return AssistantErrors.SettingsNotConfigured;
        // 0064 §7: antes de reservar se prueba descifrar la clave, sin el proveedor; una ilegible no gasta cupo.
        if (await connection.IsKeyUnreadableAsync(mode, cancellationToken)) return AssistantErrors.ProviderKeyUnreadable;
        var titleModel = available
            .Where(value => AssistantModelCompatibilityPolicy.Supports(value, AssistantEffort.Low)
                && (mode == AssistantMode.OwnKey || platform.AllowedModelIds.Contains(value.Id)))
            .OrderBy(value => value.InputPricePerMillion.Amount + value.OutputPricePerMillion.Amount)
            .ThenBy(value => value.Id).FirstOrDefault();
        var titlePrice = titleModel is null ? null : AssistantPriceSnapshotBuilder.Build(titleModel, AssistantModelReferenceBuilder.Build(titleModel));
        // 0069 §4: con la clave de la plataforma, los topes salen del resolvedor con la organización del actor (nula para una
        // persona o Plataforma), también en el turno de un worker; con clave propia, los de la organización.
        var organizationId = user.Access == Access.Business ? tenant.TenantId : null;
        var (dailyLimit, budget) = mode == AssistantMode.PlatformKey
            ? ((await limits.ResolveAsync(AssistantModuleLimitContributor.DailyMessagesKey, organizationId, cancellationToken)).Effective(null),
                user.Access == Access.Business
                    ? (await limits.ResolveAsync(AssistantModuleLimitContributor.MonthlyBudgetKey, organizationId, cancellationToken)).Amount
                    : user.Access == Access.Consumer ? platform.MonthlyPersonalBudget : null)
            : (organization!.DailyMessageLimit, organization!.MonthlyBudget);
        return new AssistantRuntimeConfiguration(mode, model, AssistantModelReferenceBuilder.Build(model), effort, dailyLimit, budget,
            platform.RetentionDays, titlePrice);
    }

    private bool MatchesAuthoring(AssistantModelPriceResponse model, AssistantEffort effort, AssistantOperationsResponse? policy, Guid inheritedModelId) =>
        policy is not { HasStoredPolicy: true } ? authoring.IsQualified(model, effort)
            : model.Id == (policy.AuthoringModelId ?? inheritedModelId) && authoring.IsQualifiedTask(model, effort, policy, channel: false);

    private static bool CanUseModel([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] AssistantModelPriceResponse? model,
        AssistantEffort effort, AssistantMode mode, IReadOnlyList<Guid> allowed, AssistantOperationsResponse? policy, bool authoringRequested) =>
        model is not null && AssistantModelCompatibilityPolicy.Supports(model, effort)
        && (mode != AssistantMode.PlatformKey || AssistantAuthoringModelPolicy.IsAllowedTask(model.Id,
            allowed, policy, policy?.AuthoringModelId, authoringRequested));
}
