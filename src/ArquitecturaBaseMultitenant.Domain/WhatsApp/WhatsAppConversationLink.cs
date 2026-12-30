using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Una conversación de la organización vinculada con la cuenta de quien escribe (ADR 0038, D2): un dato compartido. La
/// persona la ve en «Mensajes» desde que la vinculó (D5) y puede desvincularla; la organización ve que está vinculada y el
/// nombre de la cuenta. Un mensaje de un teléfono verificado registra el vínculo mínimo; la persona lo confirma
/// desde «Mi cuenta» o con el botón del bot.
/// </summary>
public sealed class WhatsAppConversationLink : Entity, IConsumerBusinessShared, IAuditable
{
    private WhatsAppConversationLink() { }

    public Guid ConsumerTenantId { get; private set; }
    public Guid BusinessTenantId { get; private set; }
    public Guid ChatId { get; private set; }
    /// <summary>La cuenta dueña del teléfono al vincular: un número reciclado no le copia nada a otra (D5).</summary>
    public Guid AccountId { get; private set; }
    public string OrganizationName { get; private set; } = string.Empty;
    /// <summary>El número de la organización en E.164, para «Seguir en WhatsApp».</summary>
    public string DisplayNumber { get; private set; } = string.Empty;
    [NotAudited]
    public string? ConsumerName { get; private set; }
    public DateTime LinkedAtUtc { get; private set; }
    public WhatsAppConversationLinkState State { get; private set; }
    public DateTime? AssistantAllowedAtUtc { get; private set; }

    public void AllowAssistant(DateTime allowedAtUtc)
    {
        if (allowedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(allowedAtUtc));
        AssistantAllowedAtUtc ??= allowedAtUtc;
    }

    public void RevokeAssistant() => AssistantAllowedAtUtc = null;
    [NotAudited]
    public DateTime? LastInboundAtUtc { get; private set; }
    [NotAudited]
    public Guid? PendingCodeId { get; private set; }
    [NotAudited]
    public DateTime? LastMessageAtUtc { get; private set; }
    [NotAudited]
    public string? LastMessagePreview { get; private set; }
    /// <summary>Nombre del formulario cuando el último mensaje visible es la respuesta de la persona («Vos: Respondiste …», E14, K1).</summary>
    [NotAudited]
    public string? LastFormName { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    /// <summary>La organización la sella el guardado; la persona es su espacio personal.</summary>
    public static WhatsAppConversationLink Create(Guid consumerTenantId, Guid chatId, Guid accountId, string? consumerName,
        string organizationName, string displayNumber, DateTime nowUtc)
    {
        if (consumerTenantId == Guid.Empty || chatId == Guid.Empty || accountId == Guid.Empty) throw new ArgumentException("Empty identifiers.");
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationName);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayNumber);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return new WhatsAppConversationLink
        {
            ConsumerTenantId = consumerTenantId,
            ChatId = chatId,
            AccountId = accountId,
            ConsumerName = TrimName(consumerName),
            OrganizationName = organizationName.Length > TextLimits.OrganizationName ? organizationName[..TextLimits.OrganizationName] : organizationName,
            DisplayNumber = displayNumber,
            LinkedAtUtc = nowUtc,
        };
    }

    public static WhatsAppConversationLink CreateUnlinked(Guid consumerTenantId, Guid chatId, Guid accountId,
        string organizationName, string displayNumber, DateTime atUtc)
    {
        var link = Create(consumerTenantId, chatId, accountId, null, organizationName, displayNumber, atUtc);
        link.State = WhatsAppConversationLinkState.Unlinked;
        link.RecordInbound(atUtc);
        return link;
    }

    public void RecordInbound(DateTime atUtc)
    {
        if (atUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(atUtc));
        if (LastInboundAtUtc is null || atUtc > LastInboundAtUtc) LastInboundAtUtc = atUtc;
    }

    public void RequestLinkCode(Guid codeId)
    {
        if (State != WhatsAppConversationLinkState.Unlinked || codeId == Guid.Empty)
            throw new InvalidOperationException("An unlinked conversation and its issued code are required.");
        PendingCodeId = codeId;
    }

    public void Link(string? consumerName, DateTime atUtc)
    {
        if (atUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(atUtc));
        if (State == WhatsAppConversationLinkState.Linked) return;
        State = WhatsAppConversationLinkState.Linked;
        LinkedAtUtc = atUtc;
        ConsumerName = TrimName(consumerName);
        PendingCodeId = null;
    }

    public void Unlink()
    {
        RevokeAssistant();
        State = WhatsAppConversationLinkState.Unlinked;
        ConsumerName = null;
        LastMessageAtUtc = null;
        PendingCodeId = null;
        ClearPreview();
    }

    public void RecordMessage(DateTime atUtc, string? preview)
    {
        if (atUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(atUtc));
        if (LastMessageAtUtc is { } last && atUtc < last) return;
        LastMessageAtUtc = atUtc;
        LastFormName = null;
        LastMessagePreview = string.IsNullOrWhiteSpace(preview) ? null
            : preview.Length <= WhatsAppChatBase.PreviewLength ? preview : preview[..WhatsAppChatBase.PreviewLength];
    }

    /// <summary>Registra la respuesta de un formulario de la persona como último mensaje visible del vínculo, dejando <see cref="LastMessagePreview"/> en <c>null</c> (E14, B10).</summary>
    public void RecordFormReply(DateTime atUtc, string? formName)
    {
        if (atUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(atUtc));
        if (LastMessageAtUtc is { } last && atUtc < last) return;
        LastMessageAtUtc = atUtc;
        LastMessagePreview = null;
        var trimmed = formName?.Trim();
        LastFormName = string.IsNullOrEmpty(trimmed)
            ? string.Empty
            : trimmed.Length <= WhatsAppFlowLimits.ScreenTitle ? trimmed : trimmed[..WhatsAppFlowLimits.ScreenTitle];
    }

    public void ReplaceConsumerCopy()
    {
        ConsumerName = null;
        LastFormName = null;
    }

    /// <summary>La retención de los chats de la organización (272): la vista previa del último mensaje vencido se borra con él.</summary>
    public void ClearPreview()
    {
        LastMessagePreview = null;
        LastFormName = null;
    }

    private static string? TrimName(string? name) => name?.Length > TextLimits.PersonDisplayName ? name[..TextLimits.PersonDisplayName] : name;
}
