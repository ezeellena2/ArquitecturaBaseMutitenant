using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Conserva los turnos y mensajes del acceso actual y recupera las opciones ofrecidas en la conversación.</summary>
public interface IAssistantTurnRepository
{
    Task<IReadOnlyList<RecoveryPosition>> ListRescuableAsync(DateTime nowUtc, DateTime createdBeforeUtc, RecoveryPosition? after, int take, CancellationToken ct);
    Task<bool> IsReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct);
    /// <summary>El vencimiento del lease de un turno que todavía corre con su lease vivo, o null (KAN-709).</summary>
    Task<DateTime?> FindLiveLeaseExpiryAsync(Guid turnId, DateTime nowUtc, CancellationToken ct);
    /// <summary>
    /// El turno listo de <paramref name="turnId"/>, bloqueado con <c>FOR UPDATE SKIP LOCKED</c> dentro de la transacción del
    /// llamador; null si no está listo o si otra copia lo tiene bloqueado.
    /// </summary>
    Task<AssistantTurnWork?> LockReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct);
    /// <summary>
    /// KAN-708: las consultas que ocupan un lugar y las que esperan antes que <paramref name="turn"/>, en su organización y, si
    /// usa la clave de Plataforma, entre todas las que la usan. Con <paramref name="lockPlaces"/> toma antes los locks de esos
    /// lugares, así dos copias que admiten a la vez cuentan una después de la otra.
    /// </summary>
    Task<AssistantTurnLoad> CountPlacesAsync(AssistantTurnWork turn, DateTime nowUtc, bool lockPlaces, CancellationToken ct);

    /// <summary>
    /// KAN-708: los locks de los lugares de una organización y, con <paramref name="platformKey"/>, de la clave de Plataforma.
    /// Los toma también quien libera un lugar antes de despertar, así una consulta que está decidiendo esperar termina de anotarse
    /// antes de que se busque a quién despertar (sin ellos podría quedar esperando sin nadie que la despierte).
    /// </summary>
    Task LockPlacesAsync(Guid? scopeTenantId, bool platformKey, CancellationToken ct);
    /// <summary>
    /// KAN-708: la consulta en espera más vieja (<see cref="AssistantTurnWork.QueuedAtUtc"/>) de la organización
    /// <paramref name="scopeTenantId"/>, bloqueada con <c>FOR UPDATE SKIP LOCKED</c>; sin las de <paramref name="except"/>.
    /// </summary>
    Task<AssistantTurnWork?> LockNextQueuedAsync(Guid? scopeTenantId, IReadOnlyCollection<Guid> except, CancellationToken ct);
    /// <summary>
    /// KAN-708: la consulta en espera más vieja con la clave de Plataforma cuya organización tiene lugar: corren menos de
    /// <paramref name="organizationPlaces"/> contando las pendientes más viejas y las de <paramref name="except"/> (las recién
    /// despertadas). Una de una organización llena no puede arrancar: despertarla dejaría dormida a otra que sí puede.
    /// </summary>
    Task<AssistantTurnWork?> LockNextPlatformKeyQueuedAsync(IReadOnlyCollection<Guid> except, int organizationPlaces, DateTime nowUtc,
        CancellationToken ct);
    Task<AssistantTurnWork?> GetWorkAsync(Guid turnId, bool forUpdate, CancellationToken ct);
    Task<AssistantTurnStreamRow?> ReadStreamAsync(Guid owner, Access access, Guid id, CancellationToken ct);
    Task<AssistantTurnTitleRow?> ReadTitleAsync(Guid owner, Access access, Guid id, CancellationToken ct);
    Task<bool> TurnExistsAsync(Guid owner, Access access, Guid id, CancellationToken ct);
    Task<IAssistantTurn?> GetAsync(Guid owner, Access access, Guid turnId, bool forUpdate, CancellationToken ct);
    /// <summary>De qué chat vino la pregunta de un turno de la organización; null si fue de la app o si se borró la conversación.</summary>
    Task<AssistantChannelQuestionRow?> FindChannelQuestionAsync(Guid owner, Guid turnId, CancellationToken ct) =>
        Task.FromResult<AssistantChannelQuestionRow?>(null);
    Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
    Task<IAssistantConversation?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct);
    Task<IReadOnlyList<AssistantHistoryMessageRow>> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
    /// <summary>Los mensajes, con el nombre de su reporte en <paramref name="culture"/> (la del turno en el worker; si falta, la del pedido).</summary>
    Task<IReadOnlyList<AssistantMessageResponse>> ListMessagesAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct, IReadOnlyList<Guid>? messageIds = null,
        System.Globalization.CultureInfo? culture = null);
    Task<bool> ValidateAttachmentsAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct);
    Task BindAttachmentsAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct);
    IAssistantTurn Add(Guid conversationId, Access access, DateTime nowUtc);
    Guid AddMessage(Guid conversationId, Access access, string role, string status, string? text, DateTime nowUtc, IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null, string? contextJson = null);
    void Add(AssistantTurnWork work);
    void Touch(IAssistantConversation conversation, DateTime nowUtc);
    void TouchActivity(IAssistantConversation conversation, DateTime nowUtc);
    Task CheckpointMessageAsync(Guid owner, Access access, IAssistantTurn turn, string? text, string? status, CancellationToken ct);
    Task FinishMessageStatusAsync(Guid owner, Access access, IAssistantTurn turn, string status, CancellationToken ct);
    Task AddSubjectsAsync(Guid owner, Access access, Guid bindingId, IReadOnlyList<Guid> subjects, IReadOnlyList<AssistantSubjectLabel> subjectLabels, CancellationToken ct,
        IReadOnlyList<Guid>? memberSubjects = null, AssistantStoredSource? source = null, string? queryKey = null, IReadOnlyList<AssistantMessageChoiceResponse>? choices = null, System.Text.Json.JsonElement? choiceArguments = null);
    Task SetSnapshotAsync(Guid owner, Access access, Guid bindingId, string? snapshot, CancellationToken ct);
    Task CancelConversationAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
}
