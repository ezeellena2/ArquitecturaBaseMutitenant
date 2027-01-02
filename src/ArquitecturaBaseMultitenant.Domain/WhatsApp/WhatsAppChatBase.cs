using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Una conversación de atención con un número de WhatsApp, de una organización o de Plataforma. Se toma, se pasa a un
/// equipo o a una persona, y la ventana de 24 horas se mide desde el último mensaje de la otra parte.
/// </summary>
public abstract class WhatsAppChatBase : Entity, IVersioned
{
    public const int PreviewLength = 120;
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public uint Version { get; private set; }
    public Guid ChannelId { get; private set; }
    /// <summary>El número de la otra parte en E.164: con él se le responde.</summary>
    public string WaId { get; private set; } = string.Empty;
    public Guid? TeamId { get; private set; }
    public Guid? AssigneeUserId { get; private set; }
    public DateTime StartedAtUtc { get; private set; }
    public DateTime LastMessageAtUtc { get; private set; }
    public DateTime? LastInboundAtUtc { get; private set; }
    public string? LastMessagePreview { get; private set; }
    /// <summary>El último mensaje es de la otra parte y nadie lo respondió todavía.</summary>
    public bool AwaitingReply { get; private set; }
    /// <summary>Desde cuándo espera que alguien lo tome; null si está tomado o nunca escribió.</summary>
    public DateTime? WaitingSinceUtc { get; private set; }
    public DateTime? TakenAtUtc { get; private set; }

    public DateTime? WindowOpenUntilUtc => LastInboundAtUtc + Window;
    public bool IsWindowOpen(DateTime nowUtc) => WindowOpenUntilUtc > nowUtc;
    public bool IsTaken => AssigneeUserId is not null;

    /// <summary>
    /// Desde cuándo espera a una persona, lo que cuenta «Chats esperando»; null si alguien lo tomó, si ya se le respondió o si lo
    /// atiende el asistente. Con <paramref name="assistantAttends"/> en falso (su módulo apagado) nadie contesta los que están en su
    /// modo: esperan a una persona los que tienen algo sin responder. El mismo criterio está en SQL en el lector de conversaciones.
    /// </summary>
    public DateTime? WaitsForPersonSince(bool assistantAttends) =>
        IsTaken || InAssistantMode && !AwaitingAfterPause && (assistantAttends || !AwaitingReply) ? null : WaitingSinceUtc;

    /// <summary>
    /// Alguien la sigue: la tomó una persona o la espera un equipo. El bot no se mete, y la respuesta a la plantilla de un
    /// operador sigue sin bot solo así (B11); sin nadie, vuelve al bot (KAN-38).
    /// </summary>
    public bool IsAttended => IsTaken || TeamId is not null;

    protected void Initialize(Guid channelId, PhoneNumber waId, DateTime nowUtc)
    {
        if (channelId == Guid.Empty) throw new ArgumentException("A channel is required.", nameof(channelId));
        ArgumentNullException.ThrowIfNull(waId);
        RequireUtc(nowUtc);
        ChannelId = channelId; WaId = waId.Value; StartedAtUtc = nowUtc; LastMessageAtUtc = nowUtc;
    }

    /// <summary>
    /// Un mensaje de la otra parte: abre la ventana y, si nadie lo tomó, queda esperando. Si ya se le respondió desde el
    /// celular (Meta entregó primero el eco, con una hora posterior, KAN-44), abre la ventana pero no vuelve a esperar.
    /// </summary>
    public void RecordInbound(DateTime occurredAtUtc, string? preview, bool answeredFromPhone = false)
    {
        RequireUtc(occurredAtUtc);
        if (LastInboundAtUtc is null || occurredAtUtc >= LastInboundAtUtc)
        {
            LastInboundAtUtc = occurredAtUtc;
            ClearPausedReply();
        }
        if (occurredAtUtc >= LastMessageAtUtc)
        {
            LastMessageAtUtc = occurredAtUtc;
            LastMessagePreview = Preview(preview);
            OnNonFormMessageRecorded();
        }
        if (answeredFromPhone) return;
        AwaitingReply = true;
        if (!IsTaken) WaitingSinceUtc ??= occurredAtUtc;
    }

    /// <summary>Un mensaje que salió hacia la otra parte (respuesta, plantilla o bot).</summary>
    public void RecordOutbound(DateTime nowUtc, string? preview)
    {
        RequireUtc(nowUtc);
        LastMessageAtUtc = nowUtc;
        LastMessagePreview = Preview(preview);
        AwaitingReply = false;
        ClearPausedReply();
        // Contestó el asistente: lo próximo que escriba la otra parte empieza a esperar de nuevo.
        if (InAssistantMode) WaitingSinceUtc = null;
        OnNonFormMessageRecorded();
    }

    /// <summary>Un aviso no responde al mensaje que atiende la bandeja.</summary>
    public void RecordNotice(DateTime nowUtc, string? preview)
    {
        RequireUtc(nowUtc);
        if (nowUtc < LastMessageAtUtc) return;
        LastMessageAtUtc = nowUtc;
        LastMessagePreview = Preview(preview);
        OnNonFormMessageRecorded();
    }

    /// <summary>
    /// Una respuesta enviada desde el celular en coexistencia (B10): si no llegó un mensaje posterior del cliente, el chat
    /// queda respondido y deja de esperar a una persona, sin abrir la ventana de 24 horas ni cambiar quién lo tiene tomado ni su
    /// equipo.
    /// </summary>
    public void RecordPhoneEcho(DateTime occurredAtUtc, string? preview)
    {
        RequireUtc(occurredAtUtc);
        var answersLatestInbound = LastInboundAtUtc is null || occurredAtUtc >= LastInboundAtUtc;
        if (occurredAtUtc >= LastMessageAtUtc)
        {
            LastMessageAtUtc = occurredAtUtc;
            LastMessagePreview = Preview(preview);
            OnNonFormMessageRecorded();
        }
        else if (answersLatestInbound && LastMessagePreview is null && !HasLastFormMessage)
        {
            LastMessagePreview = Preview(preview);
        }
        if (answersLatestInbound)
        {
            AwaitingReply = false;
            StopWaiting();
            OnAnsweredFromPhone();
        }
    }

    /// <summary>
    /// Un mensaje del bot: no cuenta como respuesta de una persona, así que el chat sigue esperando si nadie lo atendió.
    /// </summary>
    public void RecordBotReply(DateTime nowUtc, string? preview)
    {
        RequireUtc(nowUtc);
        if (nowUtc >= LastMessageAtUtc)
        {
            LastMessageAtUtc = nowUtc;
            LastMessagePreview = Preview(preview);
            OnNonFormMessageRecorded();
        }
    }

    /// <summary>
    /// El Asistente de quien escribió contestó todo lo que el chat tenía sin contestar: deja de esperar a una persona. Quien llama comprobó
    /// antes, con el chat bloqueado, que no quede nada más.
    /// </summary>
    public void CompletePrivateAnswers()
    {
        AwaitingReply = false;
        StopWaiting();
    }

    protected virtual bool HasLastFormMessage => false;

    protected virtual bool InAssistantMode => false;

    protected virtual bool AwaitingAfterPause => false;

    protected virtual void ClearPausedReply() { }

    protected void ResumeWaiting(DateTime nowUtc)
    {
        WaitForPerson(nowUtc);
        AwaitingReply = true;
    }

    /// <summary>
    /// Una persona lo dio por resuelto y la otra parte no volvió a escribir: no espera a nadie, aunque su último mensaje siga sin
    /// respuesta.
    /// </summary>
    protected virtual bool IsResolved => false;

    /// <summary>Desde cuándo lo derivó el asistente y nadie lo atendió: espera aunque el último mensaje sea la despedida.</summary>
    protected virtual DateTime? DerivedAtUtc => null;

    protected virtual void OnNonFormMessageRecorded() { }

    protected virtual void OnAnsweredFromPhone() { }

    /// <summary>Deja de esperar a una persona sin que nadie lo tome.</summary>
    protected void StopWaiting()
    {
        WaitingSinceUtc = null;
        ClearPausedReply();
    }

    /// <summary>La retención de los chats (272): la vista previa del último mensaje vencido se borra con él.</summary>
    public void ClearPreview() => LastMessagePreview = null;

    /// <summary>
    /// Una conversación nueva (la ventana de 24 horas se había cerrado) vuelve a pasar por el bot: sin equipo ni quien la tome.
    /// </summary>
    public void RestartWithBot()
    {
        TeamId = null;
        ReleaseToAssistant();
    }

    /// <summary>
    /// Vuelve al asistente: se suelta a quien la tenía, pero el equipo queda, porque decide qué asistente contesta (E24).
    /// </summary>
    public void ReleaseToAssistant()
    {
        ClearPausedReply();
        AssigneeUserId = null; TakenAtUtc = null; WaitingSinceUtc = null;
    }

    /// <summary>El asistente lo derivó: la espera de una persona empieza ahí, no cuando escribió la otra parte.</summary>
    protected void WaitForPerson(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (!IsTaken) WaitingSinceUtc = nowUtc;
    }

    /// <summary>Lo toma una persona; si ya lo tomó otra, no cambia.</summary>
    public Result Take(Guid userId, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user is required.", nameof(userId));
        RequireUtc(nowUtc);
        if (AssigneeUserId is { } current && current != userId) return Result.Failure(Error.Conflict(WhatsAppErrors.ConversationTakenByOtherCode, "Taken by other."));
        if (AssigneeUserId == userId) return Result.Success();
        ClearPausedReply();
        AssigneeUserId = userId; TakenAtUtc = nowUtc; WaitingSinceUtc = null;
        return Result.Success();
    }

    /// <summary>
    /// Pasa la conversación a un equipo (sin tomar) o a una persona (tomada por ella), o la suelta. Sin tomar vuelve a esperar, salvo que
    /// ya esté resuelta.
    /// </summary>
    public void Transfer(Guid? teamId, Guid? userId, DateTime nowUtc)
    {
        if (teamId == Guid.Empty || userId == Guid.Empty) throw new ArgumentException("Empty identifiers are invalid.");
        RequireUtc(nowUtc);
        ClearPausedReply();
        var previousWaitingSinceUtc = IsTaken ? null : WaitingSinceUtc;
        if (teamId is not null) TeamId = teamId;
        AssigneeUserId = userId;
        TakenAtUtc = userId is null ? null : nowUtc;
        WaitingSinceUtc = userId is not null || IsResolved ? null
            : AwaitingReply ? LastInboundAtUtc ?? nowUtc : DerivedAtUtc ?? previousWaitingSinceUtc;
    }

    /// <summary>El bot la deriva a un equipo; no cambia a quién la tomó.</summary>
    public void RouteToTeam(Guid teamId)
    {
        if (teamId == Guid.Empty) throw new ArgumentException("A team is required.", nameof(teamId));
        TeamId = teamId;
    }

    /// <summary>El equipo se borró: la conversación queda sin equipo.</summary>
    public void LeaveTeam() => TeamId = null;

    private static string? Preview(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length <= PreviewLength ? text : text[..PreviewLength];

    protected static void RequireUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(value));
    }
}
