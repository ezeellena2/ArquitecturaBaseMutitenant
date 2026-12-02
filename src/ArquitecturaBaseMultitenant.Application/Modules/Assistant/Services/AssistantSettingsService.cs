using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantSettingsService(IAssistantSettingsReader reader, AssistantSettingsBuilder builder,
    AssistantSettingsWriter writer, AssistantSettingsSelectionPolicy selection, IChatClientFactory clients, ICurrencyCatalog currencies, IUnitOfWork unitOfWork,
    IRequestValidator validator, TimeProvider clock, ModuleLimitResolver limits, ITenantContext tenant,
    ILogger<AssistantSettingsService> logger) : IAssistantSettingsService
{
    public Task<Result<OrganizationAssistantSettingsResponse>> GetOrganizationAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<OrganizationAssistantSettingsResponse>(logger, clock, "AssistantSettingsGetOrganization", async () => await builder.BuildAsync(cancellationToken));

    public Task<Result<VersionResponse>> UpdateOrganizationAsync(UpdateOrganizationAssistantSettingsRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "AssistantSettingsUpdateOrganization", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (request.Mode == AssistantMode.OwnKey && request.MonthlyBudget is null && (await reader.FindOrganizationAsync(cancellationToken))?.MonthlyBudget is null)
                // 0069 §4: el valor de entrada del presupuesto propio es el tope de la plataforma, que da el resolvedor.
                request = request with { MonthlyBudget = (await limits.ResolveAsync(AssistantModuleLimitContributor.MonthlyBudgetKey, tenant.TenantId, cancellationToken)).Amount };
            if (request.MonthlyBudget is not null)
            {
                var rounded = await NormalizeBudgetAsync(request.MonthlyBudget, cancellationToken);
                if (rounded.IsFailure) return rounded.Error;
                request = request with { MonthlyBudget = rounded.Value };
                if (await validator.ValidateAsync(request, cancellationToken) is { } normalizedInvalid) return normalizedInvalid;
            }
            if (request.KeyAction == AssistantKeyAction.Replace)
            {
                var current = await builder.BuildAsync(cancellationToken);
                if (request.Mode != AssistantMode.OwnKey) return AssistantErrors.SettingsKeyRejected;
                if (!current.AllowOwnKey) return AssistantErrors.SettingsOwnKeyNotAllowed;
                if (!current.HasAlertRecipient) return AssistantErrors.SettingsAlertRecipientRequired;
                var eligible = AssistantSettingsSelectionPolicy.ValidateOrganization(request, current);
                if (eligible.IsFailure) return eligible.Error;
                var accepted = await clients.ValidateKeyAsync(request.ApiKey!, request.ModelId!.Value, cancellationToken);
                if (accepted.IsFailure) return accepted.Error;
            }
            var result = await unitOfWork.ExecuteInTransactionAsync(ct => writer.UpdateOrganizationAsync(request, ct), CommitPolicy.OnSuccess, cancellationToken);
            return VersionResponse.Of(result);
        });

    public Task<Result<PlatformAssistantSettingsResponse>> GetPlatformAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformAssistantSettingsResponse>(logger, clock, "AssistantSettingsGetPlatform", async () => await builder.BuildPlatformAsync(cancellationToken));

    public Task<Result<VersionResponse>> UpdatePlatformAsync(UpdatePlatformAssistantSettingsRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "AssistantSettingsUpdatePlatform", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var orgBudget = await NormalizeBudgetAsync(request.MonthlyOrganizationBudget!, cancellationToken);
            if (orgBudget.IsFailure) return orgBudget.Error;
            Money? normalizedPersonal = null;
            if (request.MonthlyPersonalBudget is not null)
            {
                var personalBudget = await NormalizeBudgetAsync(request.MonthlyPersonalBudget, cancellationToken);
                if (personalBudget.IsFailure) return personalBudget.Error;
                normalizedPersonal = personalBudget.Value;
            }
            request = request with { MonthlyOrganizationBudget = orgBudget.Value, MonthlyPersonalBudget = normalizedPersonal };
            if (await validator.ValidateAsync(request, cancellationToken) is { } normalizedInvalid) return normalizedInvalid;
            if (request.KeyAction == AssistantKeyAction.Replace)
            {
                var eligible = await selection.ValidatePlatformAsync(request, cancellationToken);
                if (eligible.IsFailure) return eligible.Error;
                var accepted = await clients.ValidateKeyAsync(request.ApiKey!, request.DefaultModelId!.Value, cancellationToken);
                if (accepted.IsFailure) return accepted.Error;
            }
            var result = await unitOfWork.ExecuteInTransactionAsync(ct => writer.UpdatePlatformAsync(request, ct), CommitPolicy.OnSuccess, cancellationToken);
            return VersionResponse.Of(result);
        });

    public Task<Result<uint>> GetSettingsVersionAsync(AssistantMode funding, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<uint>(logger, clock, "AssistantSettingsGetVersion", async () => (await StoredAsync(funding, cancellationToken)).Version);

    public Task<Result> RecordProviderOutcomeAsync(AssistantMode funding, string? failureCode, uint settingsVersion, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "AssistantSettingsRecordProviderOutcome", async () =>
        {
            if (failureCode is not null && !AssistantProviderIssuePolicy.IsRecorded(failureCode)) return Result.Success();
            // Leer antes evita una transacción y un lock por cada turno: solo se escribe cuando cambia la falla y el turno usó la
            // configuración de ahora. Adentro, con el lock, se vuelve a comparar.
            var (issue, version) = await StoredAsync(funding, cancellationToken);
            if (version != settingsVersion || issue == failureCode) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(ct => writer.RecordProviderIssueAsync(funding, failureCode, settingsVersion, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    private async Task<(string? Issue, uint Version)> StoredAsync(AssistantMode funding, CancellationToken ct)
    {
        if (funding == AssistantMode.OwnKey)
            return await reader.FindOrganizationAsync(ct) is { } organization ? (organization.ProviderIssueCode, organization.Version) : (null, 0);
        var platform = await reader.FindPlatformAsync(ct);
        return (platform.ProviderIssue, platform.Version);
    }

    private async Task<Result<Money>> NormalizeBudgetAsync(Money value, CancellationToken ct)
    {
        var currency = await currencies.FindAsync(value.Currency.Value, ct);
        return currency is not { IsEnabled: true, MinorUnits: { } units } ? CurrencyCodeErrors.Invalid : value.Round(units);
    }
}
