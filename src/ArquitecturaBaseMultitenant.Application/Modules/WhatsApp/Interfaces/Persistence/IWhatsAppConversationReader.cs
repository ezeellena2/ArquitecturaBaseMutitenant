using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Lee las bandejas: Clientes o Internos de la organización del claim (inbox) o las consultas de Plataforma (inbox null).
/// El estado de un mensaje que salió se deriva del outbox y de lo que informó Meta, sin escribir en otra organización.
/// </summary>
public interface IWhatsAppConversationReader
{
    /// <summary>Las rutas de chats propios para publicar un aviso sin leer texto, números ni nombres.</summary>
    Task<IReadOnlyList<WhatsAppLiveNoticeRouteRow>> ListLiveNoticeRoutesAsync(IReadOnlyCollection<Guid> chatIds, CancellationToken ct);
    /// <summary>Las más recientes primero; search busca en el nombre del contacto y en el número.</summary>
    Task<PagedResult<WhatsAppConversationRow>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request, Guid userId,
        CancellationToken ct);
    Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct);
    /// <summary>La bandeja entera, o solo las que nadie tomó.</summary>
    Task<int> CountAsync(WhatsAppInbox? inbox, bool untaken, CancellationToken ct);
    /// <summary>La página 1 trae los más recientes, en orden descendente.</summary>
    Task<PagedResult<WhatsAppChatMessageResponse>> ListMessagesAsync(WhatsAppInbox? inbox, Guid chatId, PagedRequest request, CancellationToken ct);
    /// <summary>Un mensaje de esa conversación, con su estado como lo lee la bandeja; null si es de otra.</summary>
    Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId, CancellationToken ct);
    /// <summary>Cuántas conversaciones de la bandeja tiene tomadas cada cuenta.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ListTakenCountsAsync(WhatsAppInbox? inbox, IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    /// <summary>
    /// Por equipo, las conversaciones que esperan a una persona y desde cuándo espera la más vieja, con el criterio de
    /// <see cref="WhatsAppChatBase.WaitsForPersonSince"/>.
    /// </summary>
    Task<IReadOnlyList<WhatsAppWaitingRow>> ListWaitingAsync(bool platform, bool assistantAttends, CancellationToken ct);
    /// <summary>Si en el equipo espera a una persona otra conversación que <paramref name="chatId"/>, que cambia en esta transacción.</summary>
    Task<bool> ExistsOtherWaitingAsync(bool platform, Guid teamId, Guid chatId, bool assistantAttends, CancellationToken ct);
    /// <summary>Hay un mensaje saliente del chat en cola, en curso o esperando reintento en el outbox (un «Sin confirmar» no cuenta, 240).</summary>
    Task<bool> ExistsPendingOutboundAsync(Guid chatId, CancellationToken ct);
    /// <summary>Los <c>RecordId</c> asociados a sesiones de formulario completadas, en una sola consulta (E14, B10).</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ListSessionRecordIdsAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct);
}

public sealed record WhatsAppLiveNoticeRouteRow(Guid ChatId, WhatsAppInbox Inbox, Guid? CompanyId);

public sealed record WhatsAppWaitingRow(Guid TeamId, int Count, DateTime OldestWaitingSinceUtc);

/// <summary>
/// Una conversación con lo que la bandeja muestra: el contacto (Clientes), el miembro (Internos), el equipo, quien la tomó
/// (cuenta y, en la organización, su miembro) y el número que la recibió.
/// </summary>
public sealed record WhatsAppConversationRow(Guid Id, WhatsAppInbox? Inbox, Guid? ContactId, string? ContactName, IReadOnlyList<string> Tags,
    Guid? MemberUserId, string WaId, string? LastMessagePreview, DateTime LastMessageAtUtc, bool AwaitingReply, Guid? TeamId, string? TeamName,
    Guid? AssigneeUserId, Guid? AssigneeMemberId, DateTime? LastInboundAtUtc, Guid ChannelId, string? ChannelNumber,
    WhatsAppNumberStatus ChannelStatus, uint Version, bool LinkedToAccount = false, WhatsAppConsent? ContactConsent = null, string? ChannelWabaId = null,
    DateTime? ChannelRestrictedUntilUtc = null, bool ChannelIsPermanentlyRestricted = false, WhatsAppConversationLastFormResponse? LastForm = null)
{
    public WhatsAppAttentionMode? AttentionMode { get; init; }
    public Guid? AssignedAssistantId { get; init; }
    public bool BotMenuPending { get; init; }
    public bool? Pinned { get; init; }
    public DateTime? NeedsPersonAtUtc { get; init; }
    public WhatsAppNeedsPersonReason? NeedsPersonReason { get; init; }
    public int? NeedsPersonReplyLimit { get; init; }

    public override string ToString() => nameof(WhatsAppConversationRow);
}
