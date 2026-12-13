using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record PlatformAssistantSettingsResponse(Guid DefaultModelId, IReadOnlyList<Guid> AllowedModelIds, AssistantEffort Effort, int DailyMessageLimit, Money MonthlyOrganizationBudget, Money MonthlyPersonalBudget, bool PersonalEnabled, int RetentionDays, bool HasKey, string? MaskedKeySuffix, uint Version)
{
    /// <summary>La última falla del proveedor que arregla quien ve esta configuración (ADR 0064 §7, B13); null sin falla.</summary>
    public string? ProviderIssue { get; init; }

    /// <summary>El proveedor guardado no lo conoce esta versión: la conexión queda pausada (ADR 0064 §6, B13).</summary>
    public bool UnsupportedProvider { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxReplyLength { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxRepliesPerDay { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxFormOffersPerDay { get; init; }

    /// <summary>KAN-708: las consultas de una organización que corren a la vez.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxConcurrentTurnsPerOrganization { get; init; }

    /// <summary>KAN-708: las consultas con la clave de Plataforma que corren a la vez, entre todas las organizaciones.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxConcurrentPlatformKeyTurns { get; init; }
}
