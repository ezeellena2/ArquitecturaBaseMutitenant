using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Agrupa los mensajes, las citas y los cambios de estado de una notificación de WhatsApp.</summary>
public sealed record WhatsAppWebhookBatch(IReadOnlyList<WhatsAppWebhookMessage> Messages, IReadOnlyList<WhatsAppWebhookStatus> Statuses,
    IReadOnlyList<WhatsAppWebhookTemplate>? Templates = null, IReadOnlyList<WhatsAppWebhookEcho>? Echoes = null,
    IReadOnlyList<WhatsAppWebhookAccountUpdate>? Accounts = null, IReadOnlyList<WhatsAppWebhookQualityUpdate>? Qualities = null)
{
    public IReadOnlyList<WhatsAppWebhookTemplate> TemplateUpdates => Templates ?? [];
    public IReadOnlyList<WhatsAppWebhookEcho> MessageEchoes => Echoes ?? [];
    public IReadOnlyList<WhatsAppWebhookAccountUpdate> AccountUpdates => Accounts ?? [];
    public IReadOnlyList<WhatsAppWebhookQualityUpdate> QualityUpdates => Qualities ?? [];
    public override string ToString() => nameof(WhatsAppWebhookBatch);
}
/// <summary>Un cambio de estado o de categoría de una plantilla en una cuenta de WhatsApp (el id de la entrada).</summary>
public sealed record WhatsAppWebhookTemplate(string WabaId, WhatsAppMetaTemplate Update);
/// <summary>Un mensaje recibido, con el nombre del perfil de WhatsApp del remitente si Meta lo mandó (C14 de la E12) y el <c>response_json</c> si es <c>nfm_reply</c> (E14, B9).</summary>
public sealed record WhatsAppWebhookMessage(string PhoneNumberId, string Wamid, string Sender, WhatsAppMessageKind Kind,
    string? Text, string? ReplyId, DateTime OccurredAtUtc, string? ContentType = null, string? ProfileName = null,
    string? FlowResponse = null, WhatsAppWebhookMedia? Media = null, StructuredRecordLocation? Location = null)
{
    public string? LocationAddress { get; init; }
    public string? QuotedWamid { get; init; }
    public WhatsAppSharedContact? SharedContact { get; init; }
    public override string ToString() => nameof(WhatsAppWebhookMessage);
}
/// <summary>Un mensaje enviado desde la app WhatsApp Business del celular en coexistencia (<c>smb_message_echoes</c>, B10).</summary>
public sealed record WhatsAppWebhookEcho(string PhoneNumberId, string Wamid, string Recipient, WhatsAppMessageKind Kind,
    string? Text, DateTime OccurredAtUtc, string? ContentType = null, WhatsAppWebhookMedia? Media = null)
{
    public override string ToString() => nameof(WhatsAppWebhookEcho);
}
public sealed record WhatsAppWebhookMedia(string Id, string? MediaType, string? Sha256, string? FileName)
{
    public override string ToString() => nameof(WhatsAppWebhookMedia);
}

/// <summary>Un estado de entrega con el precio que informó Meta (decisión 8) y, si falló, su código.</summary>
public sealed record WhatsAppWebhookStatus(string PhoneNumberId, string Wamid, WhatsAppMessageStatus Status, DateTime OccurredAtUtc,
    string? PricingCategory = null, string? PricingType = null, int? ErrorCode = null, string? RecipientWaId = null)
{
    public const int MediaNotDownloadedError = 131052;

    public bool IsLostReplyCandidate =>
        Status == WhatsAppMessageStatus.Failed && ErrorCode == MediaNotDownloadedError && RecipientWaId is not null;

    public override string ToString() => nameof(WhatsAppWebhookStatus);
}

public enum WhatsAppWebhookAccountEvent { RestrictionApplied, RestrictionCleared }

/// <summary>
/// Restricción o reactivación de la cuenta de Meta informada por <c>account_update</c> (KAN-52), con la hora de su entrada
/// (<c>entry.time</c>) si vino: ordena los eventos, que Meta no garantiza entregar en orden.
/// </summary>
public sealed record WhatsAppWebhookAccountUpdate(string WabaId, WhatsAppWebhookAccountEvent Event, bool IsPermanent = false,
    DateTime? RestrictionUntilUtc = null, DateTime? OccurredAtUtc = null);

/// <summary>
/// Cambio de calidad de un número informado por <c>phone_number_quality_update</c> (KAN-52), con la hora de su entrada
/// (<c>entry.time</c>) si vino: ordena los avisos (KAN-676).
/// </summary>
public sealed record WhatsAppWebhookQualityUpdate(string WabaId, string? PhoneNumberId, string? DisplayNumber,
    WhatsAppQualityRating? QualityRating, bool? Flagged, DateTime? OccurredAtUtc = null)
{
    public override string ToString() => nameof(WhatsAppWebhookQualityUpdate);
}
