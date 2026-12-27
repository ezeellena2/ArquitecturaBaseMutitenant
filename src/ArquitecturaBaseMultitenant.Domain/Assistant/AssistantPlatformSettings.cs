using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Configuración global del Asistente en Plataforma: modelos, presupuestos, límites, claves y política de funcionamiento.</summary>
public sealed class AssistantPlatformSettings : Entity, IGlobalSecurityAudited, IVersioned
{
    private AssistantPlatformSettings() : base(SingletonId) { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public const string SingletonIdValue = "00000000-0000-0000-0000-000000000002";
    public static readonly Guid SingletonId = new(SingletonIdValue);
    public bool PersonalEnabled { get; private set; }
    public Guid DefaultModelId { get; private set; }
    public Guid[] AllowedModelIds { get; private set; } = [];
    public string Effort { get; private set; } = AssistantFeature.DefaultEffort;
    public int DailyMessageLimit { get; private set; } = AssistantFeature.DefaultDailyMessageLimit;
    public int MaxReplyLength { get; private set; } = AssistantAgentLimits.PlatformReplyLength;
    public int MaxRepliesPerDay { get; private set; } = AssistantAgentLimits.PlatformRepliesPerDay;
    public int MaxFormOffersPerDay { get; private set; } = AssistantAgentLimits.MaxCount;
    public int RetentionDays { get; private set; } = AssistantFeature.DefaultRetentionDays;
    /// <summary>Las consultas de una organización que corren a la vez; las demás esperan su turno (KAN-708).</summary>
    public int MaxConcurrentTurnsPerOrganization { get; private set; } = AssistantTurnPlaces.DefaultPerOrganization;
    /// <summary>Las consultas con la clave de Plataforma que corren a la vez, sumando todas las organizaciones (KAN-708).</summary>
    public int MaxConcurrentPlatformKeyTurns { get; private set; } = AssistantTurnPlaces.DefaultPlatformKey;
    public Money MonthlyOrganizationBudget { get; private set; } = null!;
    public Money? MonthlyPersonalBudget { get; private set; }
    [NotAudited] public byte[]? EncryptedApiKey { get; private set; }
    [NotAudited] public string? MaskedKeySuffix { get; private set; }
    public bool HasKeyOverride { get; private set; }
    [NotAudited] public AssistantOperationPolicy? Operations { get; private set; }
    [NotAudited] public byte[]? EncryptedSpeechApiKey { get; private set; }
    [NotAudited] public string? MaskedSpeechKeySuffix { get; private set; }
    public bool HasSpeechKeyOverride { get; private set; }

    public void UpdateOperations(AssistantOperationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!policy.IsValid()) throw new ArgumentException("Invalid assistant operation policy.", nameof(policy));
        Operations = policy;
    }

    public void ReplaceSpeechKey(byte[]? encryptedKey, string? suffix)
    {
        HasSpeechKeyOverride = true;
        EncryptedSpeechApiKey = encryptedKey?.ToArray();
        MaskedSpeechKeySuffix = suffix;
    }

    public void Update(Guid defaultModelId, Guid[] allowedModelIds, string effort, int dailyMessageLimit,
        Money monthlyOrganizationBudget, bool personalEnabled, int retentionDays) =>
        Update(defaultModelId, allowedModelIds, effort, dailyMessageLimit, monthlyOrganizationBudget,
            MonthlyPersonalBudget ?? new Money(AssistantFeature.DefaultMonthlyPersonalBudget, monthlyOrganizationBudget.Currency),
            personalEnabled, retentionDays);

    public void Update(Guid defaultModelId, Guid[] allowedModelIds, string effort, int dailyMessageLimit,
        Money monthlyOrganizationBudget, Money monthlyPersonalBudget, bool personalEnabled, int retentionDays)
    {
        ArgumentNullException.ThrowIfNull(monthlyOrganizationBudget);
        ArgumentNullException.ThrowIfNull(monthlyPersonalBudget);
        DefaultModelId = defaultModelId;
        AllowedModelIds = [.. allowedModelIds];
        Effort = effort;
        DailyMessageLimit = dailyMessageLimit;
        MonthlyOrganizationBudget = new Money(monthlyOrganizationBudget.Amount, monthlyOrganizationBudget.Currency);
        MonthlyPersonalBudget = new Money(monthlyPersonalBudget.Amount, monthlyPersonalBudget.Currency);
        PersonalEnabled = personalEnabled;
        RetentionDays = retentionDays;
    }

    public void UpdateAgentMaximums(int? length, int? replies, int? offers)
    {
        MaxReplyLength = length ?? MaxReplyLength;
        MaxRepliesPerDay = replies ?? MaxRepliesPerDay;
        MaxFormOffersPerDay = offers ?? MaxFormOffersPerDay;
    }

    public void UpdateTurnPlaces(int? perOrganization, int? platformKey)
    {
        MaxConcurrentTurnsPerOrganization = perOrganization ?? MaxConcurrentTurnsPerOrganization;
        MaxConcurrentPlatformKeyTurns = platformKey ?? MaxConcurrentPlatformKeyTurns;
    }

    public void ReplaceKey(byte[]? encryptedKey, string? suffix)
    {
        HasKeyOverride = true;
        EncryptedApiKey = encryptedKey?.ToArray();
        MaskedKeySuffix = suffix;
    }

    public static AssistantPlatformSettings Create(bool personalEnabled, Money monthlyOrganizationBudget, Money? monthlyPersonalBudget = null)
    {
        ArgumentNullException.ThrowIfNull(monthlyOrganizationBudget);
        var personalBudget = monthlyPersonalBudget ?? new Money(AssistantFeature.DefaultMonthlyPersonalBudget, monthlyOrganizationBudget.Currency);
        return new AssistantPlatformSettings
        {
            PersonalEnabled = personalEnabled,
            MonthlyOrganizationBudget = new Money(monthlyOrganizationBudget.Amount, monthlyOrganizationBudget.Currency),
            MonthlyPersonalBudget = new Money(personalBudget.Amount, personalBudget.Currency),
        };
    }

    /// <summary>Crea la fila inicial con los mismos valores predeterminados que muestra «General» antes del primer guardado.</summary>
    public static AssistantPlatformSettings CreateDefaults(CurrencyCode billingCurrency)
    {
        ArgumentNullException.ThrowIfNull(billingCurrency);
        return Create(false, new Money(AssistantFeature.DefaultMonthlyOrganizationBudget, billingCurrency),
            new Money(AssistantFeature.DefaultMonthlyPersonalBudget, billingCurrency));
    }
}
