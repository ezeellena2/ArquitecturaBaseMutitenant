using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>La correlación vigente en la organización. Una reserva vencida no acredita que el transporte no salió.</summary>
public sealed record WhatsAppBroadcastDeliveryRow(Guid OutboxMessageId, Guid BroadcastId, Guid CustomerId, string WaId,
    WhatsAppRecipientStatus RecipientStatus, int ScheduleRevision, DateTime? QueuedAtUtc, OutboxStatus Status,
    DateTime? NextAttemptAtUtc, Guid? LeaseId, DateTime? LeaseExpiresAtUtc, DateTime? DiscardAfterUtc, DateTime? SentAtUtc,
    string? LastErrorCode);

/// <summary>Solo vale hasta el menor plazo de la campaña, del outbox y de la reserva.</summary>
public sealed record WhatsAppBroadcastPermit(DateTime? UntilUtc, string? DenialCode, DateTime? LeaseEndUtc = null)
{
    public const string ConsentWithdrawn = "WhatsApp.Broadcast.ConsentWithdrawn";
    public const string Stopped = "WhatsApp.Broadcast.Stopped";
    public const string ChannelBlocked = "WhatsApp.Broadcast.ChannelBlocked";
    public const string ModuleOff = "WhatsApp.Broadcast.ModuleOff";

    /// <summary>Plataforma suspendió o cerró la organización: espera en la cola, sin gastar intentos.</summary>
    public const string OrganizationInactive = "WhatsApp.Broadcast.OrganizationInactive";

    /// <summary>Los motivos por los que un mensaje vuelve a la cola hasta que alguien lo saque o cambie lo que lo frena.</summary>
    public static bool Holds(string? code) => code is ModuleOff or Stopped or ChannelBlocked or OrganizationInactive;
}
