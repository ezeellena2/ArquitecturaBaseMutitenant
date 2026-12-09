using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Vigencias efectivas en las mismas unidades que edita Plataforma.</summary>
public sealed record OutboxValidityResponse(int BotAutoReplyMinutes, int ChatAndTemplatesHours, int BroadcastsHours,
    int AccountNoticesAndAlertsHours, int MandatoryLegalNoticesHours)
{
    public static OutboxValidityResponse Default { get; } = new(
        PlatformOutboxValidity.DefaultBotAutoReplyMinutes, PlatformOutboxValidity.DefaultStandardHours,
        PlatformOutboxValidity.DefaultStandardHours, PlatformOutboxValidity.DefaultStandardHours,
        PlatformOutboxValidity.DefaultMandatoryLegalNoticesHours);
}

/// <summary>Cuando llega el grupo, requiere los cinco plazos. Sin grupo se conserva lo guardado.</summary>
public sealed record OutboxValidityInput(int? BotAutoReplyMinutes, int? ChatAndTemplatesHours, int? BroadcastsHours,
    int? AccountNoticesAndAlertsHours, int? MandatoryLegalNoticesHours)
{
    public PlatformOutboxValidity ToSettings() =>
        new(BotAutoReplyMinutes!.Value, ChatAndTemplatesHours!.Value, BroadcastsHours!.Value,
            AccountNoticesAndAlertsHours!.Value, MandatoryLegalNoticesHours!.Value);
}
