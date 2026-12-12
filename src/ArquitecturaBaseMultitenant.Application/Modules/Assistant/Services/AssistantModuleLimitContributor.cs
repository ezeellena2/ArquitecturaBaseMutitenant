using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Los topes de la IA con la clave de la plataforma (ADR 0069 §4): el cupo de mensajes del día, que la organización no elige,
/// y el presupuesto del mes, en su moneda. Sus máximos son los de la configuración de Plataforma, leídos en cada uso.
/// Con clave propia no hay tope de la plataforma: valen los de la organización.
/// </summary>
internal sealed class AssistantModuleLimitContributor(IAssistantSettingsReader settings) : IModuleLimitContributor
{
    internal const string DailyMessagesKey = "assistant.dailyMessages";
    internal const string MonthlyBudgetKey = "assistant.monthlyBudget";
    internal const string ReplyLengthKey = "assistant.maxReplyLength";
    internal const string RepliesPerDayKey = "assistant.repliesPerDay";
    internal const string FormOffersPerDayKey = "assistant.formOffersPerDay";

    internal static IReadOnlyList<ModuleLimitDefinition> Definitions { get; } =
    [
        new(DailyMessagesKey, ModuleLimitKind.Count, null, 1),
        new(MonthlyBudgetKey, ModuleLimitKind.Amount, null, null),
        new(ReplyLengthKey, ModuleLimitKind.Count, AssistantAgentLimits.ReplyLength, AssistantAgentLimits.MinReplyLength),
        new(RepliesPerDayKey, ModuleLimitKind.Count, AssistantAgentLimits.RepliesPerDay, AssistantAgentLimits.MinCount),
        new(FormOffersPerDayKey, ModuleLimitKind.Count, AssistantAgentLimits.FormOffersPerDay, AssistantAgentLimits.MinCount),
    ];

    public IReadOnlyList<ModuleLimitDefinition> Limits => Definitions;

    public async Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken)
    {
        var platform = await settings.FindPlatformAsync(cancellationToken);
        return key switch
        {
            DailyMessagesKey => new(platform.DailyMessageLimit, null),
            MonthlyBudgetKey => new(null, platform.MonthlyOrganizationBudget),
            ReplyLengthKey => new(platform.MaxReplyLength ?? AssistantAgentLimits.PlatformReplyLength, null),
            RepliesPerDayKey => new(platform.MaxRepliesPerDay ?? AssistantAgentLimits.PlatformRepliesPerDay, null),
            FormOffersPerDayKey => new(platform.MaxFormOffersPerDay ?? AssistantAgentLimits.MaxCount, null),
            _ => throw new ArgumentException($"Module limit key '{key}' is not declared by the assistant.", nameof(key)),
        };
    }
}
