using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;

/// <summary>Consulta la configuración del Asistente en Plataforma y por organización con sus valores predeterminados.</summary>
internal sealed class AssistantSettingsReader(ApplicationDbContext context, ITenantContext tenant, IOptions<AssistantOptions> options) : IAssistantSettingsReader, IAssistantAgentLimitsReader,
    IAssistantTurnPlacesReader
{
    public async Task<AssistantTurnPlaceLimitsRow> ReadTurnPlacesAsync(CancellationToken ct) =>
        await context.Set<AssistantPlatformSettings>().AsNoTracking().Where(row => row.Id == AssistantPlatformSettings.SingletonId)
            .Select(row => new AssistantTurnPlaceLimitsRow(row.MaxConcurrentTurnsPerOrganization, row.MaxConcurrentPlatformKeyTurns))
            .SingleOrDefaultAsync(ct)
        ?? new AssistantTurnPlaceLimitsRow(AssistantTurnPlaces.DefaultPerOrganization, AssistantTurnPlaces.DefaultPlatformKey);

    public Task<AssistantAgentMaximumsRow?> ReadMaximumsAsync(CancellationToken ct) =>
        context.Set<AssistantPlatformSettings>().AsNoTracking().Where(row => row.Id == AssistantPlatformSettings.SingletonId)
            .Select(row => new AssistantAgentMaximumsRow(row.MaxReplyLength, row.MaxRepliesPerDay, row.MaxFormOffersPerDay))
            .SingleOrDefaultAsync(ct);

    public Task<bool> IsPersonalEnabledAsync(CancellationToken ct) => context.Set<AssistantPlatformSettings>().AsNoTracking().AnyAsync(value => value.Id == AssistantPlatformSettings.SingletonId && value.PersonalEnabled, ct);
    public async Task<PlatformAssistantSettingsResponse> FindPlatformAsync(CancellationToken ct)
    {
        var billingCurrency = CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value;
        var stored = await context.Set<AssistantPlatformSettings>().AsNoTracking().Where(value => value.Id == AssistantPlatformSettings.SingletonId)
            .Select(value => new
            {
                value.DefaultModelId,
                value.AllowedModelIds,
                value.Effort,
                value.DailyMessageLimit,
                value.MonthlyOrganizationBudget,
                value.MonthlyPersonalBudget,
                value.PersonalEnabled,
                value.RetentionDays,
                HasKey = value.EncryptedApiKey != null,
                value.MaskedKeySuffix,
                value.Version,
                value.HasKeyOverride,
                value.MaxReplyLength,
                value.MaxRepliesPerDay,
                value.MaxFormOffersPerDay,
                value.MaxConcurrentTurnsPerOrganization,
                value.MaxConcurrentPlatformKeyTurns,
            }).SingleOrDefaultAsync(ct);
        // B13: la falla del proveedor va en su propia fila, así anotarla no cambia la versión de la configuración.
        var issue = await context.Set<AssistantPlatformProviderIssue>().AsNoTracking().Select(value => value.Code).SingleOrDefaultAsync(ct);
        var defaults = stored is null ? AssistantPlatformSettings.CreateDefaults(billingCurrency) : null;
        var personalBudget = stored?.MonthlyPersonalBudget ?? defaults?.MonthlyPersonalBudget
            ?? new Money(AssistantFeature.DefaultMonthlyPersonalBudget, billingCurrency);
        var row = stored is null
            ? new PlatformAssistantSettingsResponse(defaults!.DefaultModelId, defaults.AllowedModelIds,
                Enum.Parse<AssistantEffort>(defaults.Effort), defaults.DailyMessageLimit,
                defaults.MonthlyOrganizationBudget, personalBudget, defaults.PersonalEnabled,
                defaults.RetentionDays, false, null, 0)
            : new PlatformAssistantSettingsResponse(stored.DefaultModelId, stored.AllowedModelIds, Enum.Parse<AssistantEffort>(stored.Effort), stored.DailyMessageLimit,
                stored.MonthlyOrganizationBudget, personalBudget, stored.PersonalEnabled, stored.RetentionDays, stored.HasKey, stored.MaskedKeySuffix, stored.Version);
        row = row with
        {
            ProviderIssue = issue,
            MaxReplyLength = stored?.MaxReplyLength ?? defaults!.MaxReplyLength,
            MaxRepliesPerDay = stored?.MaxRepliesPerDay ?? defaults!.MaxRepliesPerDay,
            MaxFormOffersPerDay = stored?.MaxFormOffersPerDay ?? defaults!.MaxFormOffersPerDay,
            MaxConcurrentTurnsPerOrganization = stored?.MaxConcurrentTurnsPerOrganization ?? defaults!.MaxConcurrentTurnsPerOrganization,
            MaxConcurrentPlatformKeyTurns = stored?.MaxConcurrentPlatformKeyTurns ?? defaults!.MaxConcurrentPlatformKeyTurns,
        };
        var overridden = stored?.HasKeyOverride ?? false;
        var fallback = !overridden && !row.HasKey && !string.IsNullOrWhiteSpace(options.Value.Platform.ApiKey);
        return row with { HasKey = row.HasKey || fallback, MaskedKeySuffix = fallback ? Suffix(options.Value.Platform.ApiKey!) : row.MaskedKeySuffix };
    }
    public async Task<AssistantOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var row = await context.Set<AssistantOrganizationSettings>().AsNoTracking().Where(value => value.TenantId == tenantId)
            .Select(value => new AssistantOrganizationSettingsRow(Enum.Parse<AssistantMode>(value.Mode), value.ModelId,
                Enum.Parse<AssistantEffort>(value.Effort), value.DailyMessageLimit, value.MonthlyBudget, value.RetentionDays,
                value.EncryptedApiKey != null, value.MaskedKeySuffix, value.Version, null)
            {
                EmployeeWhatsAppEnabled = value.EmployeeWhatsAppEnabled,
            }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var issue = await context.Set<AssistantOrganizationProviderIssue>().AsNoTracking().Where(value => value.TenantId == tenantId)
            .Select(value => value.Code).SingleOrDefaultAsync(ct);
        return row with { ProviderIssueCode = issue };
    }
    public async Task<AssistantPolicyResponse> FindPolicyAsync(Guid tenantId, CancellationToken ct) =>
        await context.Set<AssistantOrganizationPolicy>().AsNoTracking().Where(value => value.OrganizationId == tenantId)
            .Select(value => new AssistantPolicyResponse(value.AllowOwnKey, value.Version)).SingleOrDefaultAsync(ct) ?? new(false, 0);

    public async Task<AssistantKeyMaterial> FindPlatformKeyAsync(CancellationToken ct) =>
        await context.Set<AssistantPlatformSettings>().AsNoTracking().Where(value => value.Id == AssistantPlatformSettings.SingletonId)
            .Select(value => new AssistantKeyMaterial(value.EncryptedApiKey, value.MaskedKeySuffix, value.HasKeyOverride)).SingleOrDefaultAsync(ct) ?? new(null, null, false);

    public async Task<AssistantKeyMaterial> FindOrganizationKeyAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<AssistantOrganizationSettings>().AsNoTracking().Where(value => value.TenantId == tenantId)
            .Select(value => new AssistantKeyMaterial(value.EncryptedApiKey, value.MaskedKeySuffix, true)).SingleOrDefaultAsync(ct) ?? new(null, null, true);
    }
    private static string Suffix(string key) => key[^Math.Min(4, key.Length)..];
}
