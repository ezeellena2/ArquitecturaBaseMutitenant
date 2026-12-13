using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Payload transitorio; se serializa exclusivamente en el outbox cifrado. <see cref="BroadcastOrganizationId"/> va solo en
/// los mensajes de una difusión: la organización cuyo módulo tiene que estar prendido para que salga. <see cref="BroadcastId"/>,
/// con ella, es la difusión, que tiene que seguir sin pausa ni cancelación cuando sale (KAN-54). Una versión anterior los
/// ignora al leerlos, y un payload anterior, sin ellos, sale como siempre.
/// </summary>
public sealed record WhatsAppOutboundMessage(string PhoneNumberId, string To, string TemplateName,
    string Language, IReadOnlyList<string> BodyParameters, string? ButtonParameter = null,
    bool IsAuthentication = false, string? Body = null, string? Footer = null,
    string? LinkLabel = null, string? LinkUrl = null, IReadOnlyList<WhatsAppReplyButton>? ReplyButtons = null,
    DateTime? ReplyExpiresAtUtc = null, Guid? ChannelId = null, string? ListButton = null, IReadOnlyList<WhatsAppReplyButton>? ListRows = null,
    string? QuickReplyPayload = null, Guid? BroadcastOrganizationId = null, Guid? BroadcastId = null,
    WhatsAppOutboundFlow? Flow = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OrganizationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FileId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WhatsAppMediaKind? FileKind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FileCaption = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? DeliveryExpiresAtUtc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool LocationRequest = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WhatsAppOutboundFormNotice? FormNotice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AssistantManaged = false)
{
    /// <summary>Topes de Meta para la lista interactiva: el botón que la abre y cada fila.</summary>
    public const int MaxListButton = 20;
    public const int MaxListRowTitle = 24;
    private const int MaxMenuRows = ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppFeature.MaxMenuOptions;

    public WhatsAppMessageKind Kind => FileId is not null || FormNotice is { DocumentId: not null } && Body is not null
        ? WhatsAppMessageKind.Media
        : ReplyKind;
    private WhatsAppMessageKind ReplyKind => Body is not null
        ? LocationRequest || Flow is not null || LinkUrl is not null || ReplyButtons?.Count > 0 || ListRows?.Count > 0
            ? WhatsAppMessageKind.Interactive
            : WhatsAppMessageKind.Text
        : IsAuthentication ? WhatsAppMessageKind.Authentication : WhatsAppMessageKind.Template;
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(PhoneNumberId);
        if (PhoneNumberId.Length > ArquitecturaBaseMultitenant.Domain.Common.TextLimits.ShortName) throw new ArgumentException("Invalid technical number identifier.");
        if (PhoneNumber.Create(To).IsFailure) throw new ArgumentException("Canonical phone required.");
        if (FormNotice is { } notice)
            ValidateFormNotice(notice);
        if (LocationRequest && (OrganizationId is not { } organization || organization == Guid.Empty || Body is null
            || Flow is not null || FileId is not null || LinkUrl is not null || ReplyButtons is not null || ListRows is not null))
            throw new ArgumentException("Invalid organization location request.");
        if (FileId is not null)
        {
            ValidateFile();
            return;
        }
        if (Body is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(Body);
            if (ReplyExpiresAtUtc is not { Kind: DateTimeKind.Utc }) throw new ArgumentException("UTC reply expiry required.");
            if (Flow is { } flow)
            {
                if (IsAuthentication || LinkUrl is not null || ReplyButtons is not null || ListRows is not null)
                    throw new ArgumentException("Invalid flow shape.");
                if (Body.Length > WhatsAppTextLimits.FlowMessageBody)
                    throw new ArgumentException("Flow message body exceeds limit.");
                flow.Validate();
                return;
            }
            if (IsAuthentication || LinkUrl is not null && ReplyButtons?.Count > 0) throw new ArgumentException("Invalid reply shape.");
            if (LinkUrl is not null && (!Uri.TryCreate(LinkUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrWhiteSpace(LinkLabel))) throw new ArgumentException("HTTPS CTA required.");
            if (ReplyButtons is { Count: > 3 }) throw new ArgumentException("At most three reply buttons.");
            if (ListRows is not null && (LinkUrl is not null || ReplyButtons is not null || ListRows.Count is 0 or > MaxMenuRows
                || ListButton is not { Length: > 0 and <= MaxListButton } || ListRows.Any(row => row.Title is not { Length: > 0 and <= MaxListRowTitle }
                    || !BotButtons.IsKnown(row.Id) && !WhatsAppDocumentChoicePayload.TryRead(row.Id, out _, out _))))
                throw new ArgumentException("Invalid list shape.");
            return;
        }
        if (Flow is not null) throw new ArgumentException("Flow message requires body text.");
        ArgumentException.ThrowIfNullOrWhiteSpace(TemplateName);
        // Las del sistema van en es o en; las de una organización, en el código de Meta de su cultura (es_AR).
        if (Language is not { Length: >= 2 and <= 8 } || !Language.All(character => char.IsAsciiLetter(character) || character == '_'))
            throw new ArgumentException("Unsupported template language.");
        if (QuickReplyPayload is not null && (!BotButtons.IsKnown(QuickReplyPayload) || IsAuthentication || ButtonParameter is not null))
            throw new ArgumentException("Invalid quick reply.");
        if (IsAuthentication && (BodyParameters.Count != 1 || ButtonParameter != BodyParameters[0]))
            throw new ArgumentException("Authentication body and copy button must contain the same code.");
    }

    private void ValidateFormNotice(WhatsAppOutboundFormNotice notice)
    {
        if (notice.ChatId == Guid.Empty || OrganizationId is null || OrganizationId == Guid.Empty || ChannelId is null || ChannelId == Guid.Empty
            || notice.DocumentId == Guid.Empty || notice.Location?.RecordId == Guid.Empty || notice.RecipientId == Guid.Empty
            || notice.OrganizationRoleId == Guid.Empty
            || IsAuthentication || FileId is not null || LocationRequest || Flow is not null || LinkUrl is not null
            || ReplyButtons is not null || ListRows is not null || BroadcastOrganizationId is not null || BroadcastId is not null
            || DeliveryExpiresAtUtc is not { Kind: DateTimeKind.Utc }
            || (Body is not null ? notice.TemplateId is not null || Body.Length > (notice.DocumentId is null
                    ? WhatsAppTextLimits.MessageText : WhatsAppTextLimits.ChatFileCaption)
                : notice.TemplateId is null || notice.TemplateId == Guid.Empty || notice.Location is not null))
            throw new ArgumentException("Invalid form notice shape.");
    }

    private void ValidateFile()
    {
        if (FileId == Guid.Empty || OrganizationId == Guid.Empty || ChannelId is null || ChannelId == Guid.Empty
            || FileKind is not (WhatsAppMediaKind.Image or WhatsAppMediaKind.Video or WhatsAppMediaKind.Audio or WhatsAppMediaKind.Document)
            || Body is not null || IsAuthentication || Flow is not null || BroadcastOrganizationId is not null
            || ReplyExpiresAtUtc is not { Kind: DateTimeKind.Utc } || DeliveryExpiresAtUtc is not { Kind: DateTimeKind.Utc }
            || DeliveryExpiresAtUtc > ReplyExpiresAtUtc || FileCaption?.Length > WhatsAppTextLimits.ChatFileCaption)
            throw new ArgumentException("Invalid chat file shape.");
    }

    /// <summary>
    /// Cómo se encola (ADR 0066): detrás de lo anterior del mismo chat (el número que manda y el que recibe, que la cola guarda
    /// solo como HMAC), con su turno (lo que contesta antes que los avisos) y su vencimiento obligatorio (<paramref name="discardAfterUtc"/>).
    /// </summary>
    public OutboxEnqueueOptions QueueOptions(OutboxPriority priority, DateTime discardAfterUtc, DateTime? notBeforeUtc = null)
    {
        var organizationId = OrganizationId ?? BroadcastOrganizationId;
        return new(PhoneNumberId + "|" + To, priority, DiscardAfterUtc: discardAfterUtc, TenantId: organizationId, NotBeforeUtc: notBeforeUtc);
    }

    public override string ToString() => nameof(WhatsAppOutboundMessage);
}

public sealed record WhatsAppOutboundFormNotice(Guid ChatId, Guid RecipientId, Guid? TemplateId, Guid? DocumentId,
    ArquitecturaBaseMultitenant.Application.Models.StructuredData.StructuredActionLocation? Location,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? VerifiedCustomerAccountId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OrganizationRoleId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RecordId = null)
{
    public override string ToString() => nameof(WhatsAppOutboundFormNotice);
}

internal sealed record WhatsAppOutboundFile(Guid Id, Guid? OrganizationId, WhatsAppMediaKind Kind, string? Caption)
{
    public override string ToString() => nameof(WhatsAppOutboundFile);
}

public sealed record WhatsAppReplyButton(string Id, string Title);

/// <summary>
/// Variante interactiva de tipo Flow dentro de <see cref="WhatsAppOutboundMessage"/> (E14, §14 y B8): usa <see cref="FlowId"/> o,
/// cuando el vínculo se resolvió con «Salió» sin identificador de Meta (§6.4), <see cref="FlowName"/>; nunca imprime <see cref="FlowToken"/>.
/// </summary>
public sealed record WhatsAppOutboundFlow(
    string? FlowId,
    string? FlowName,
    string FlowToken,
    string FlowCta,
    string Screen,
    string? DataJson = null)
{
    public void Validate()
    {
        var hasId = !string.IsNullOrWhiteSpace(FlowId);
        var hasName = !string.IsNullOrWhiteSpace(FlowName);
        if (!hasId && !hasName) throw new ArgumentException("A flow id or flow name is required.");
        if (hasId && FlowId!.Length > WhatsAppTextLimits.MetaIdentifier) throw new ArgumentException("Invalid flow id.");
        if (hasName && FlowName!.Length > WhatsAppFlowLimits.FlowName) throw new ArgumentException("Invalid flow name.");
        if (string.IsNullOrWhiteSpace(FlowToken) || FlowToken.Length > WhatsAppFlowLimits.FlowTokenMaxLength)
            throw new ArgumentException("Invalid flow token.");
        if (string.IsNullOrWhiteSpace(FlowCta) || FlowCta.Length > WhatsAppFlowLimits.FlowCtaMaxLength)
            throw new ArgumentException("Invalid flow CTA.");
        ArgumentException.ThrowIfNullOrWhiteSpace(Screen);
    }

    public override string ToString() => nameof(WhatsAppOutboundFlow);
}
