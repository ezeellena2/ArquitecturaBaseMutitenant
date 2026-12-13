using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioPolicy(AssistantAudioAccessPolicy access,
    AssistantTurnPreparationBuilder preparation, ModuleLimitResolver limits, AssistantLimitGuard admission, AssistantSpeechModelPolicy models)
{
    internal async Task<Result<AssistantFinanceAdmission>> PrepareAsync(Guid operationId, CancellationToken ct)
    {
        var allowed = await access.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var prepared = await preparation.BuildAsync(null, ct);
        if (prepared.IsFailure) return prepared.Error;
        var actor = prepared.Value.Actor;
        if (actor.TenantId is not { } organizationId || await models.ReadAsync(ct) is not { } model)
            return AssistantErrors.SettingsNotConfigured;
        var daily = (await limits.ResolveAsync(AssistantModuleLimitContributor.DailyMessagesKey, organizationId, ct)).Effective(null);
        var monthly = (await limits.ResolveAsync(AssistantModuleLimitContributor.MonthlyBudgetKey, organizationId, ct)).Amount;
        if (monthly is null) return AssistantErrors.SettingsNotConfigured;
        var finance = new AssistantFinanceAdmission(operationId, new AssistantFinancialBinding(actor.OwnerUserId, Access.Business, organizationId),
            AssistantMode.PlatformKey, daily, monthly, prepared.Value.OrganizationTimeZoneId,
            AssistantPriceSnapshotBuilder.Build(model, AssistantModelReferenceBuilder.Build(model)), null)
        { SingleCall = true };
        var admitted = await admission.CheckAsync(finance, ct);
        return admitted.IsFailure ? admitted.Error : finance;
    }
}
