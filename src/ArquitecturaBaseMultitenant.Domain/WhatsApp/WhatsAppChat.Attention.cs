namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Gestiona el modo de atención (Asistente o persona), derivaciones, retorno automático y turnos de atención del chat.</summary>
public sealed partial class WhatsAppChat
{
    public WhatsAppAttentionMode AttentionMode { get; private set; } = WhatsAppAttentionMode.Person;
    public bool Pinned { get; private set; }
    public DateTime? NeedsPersonAtUtc { get; private set; }
    public WhatsAppNeedsPersonReason? NeedsPersonReason { get; private set; }
    public int? NeedsPersonReplyLimit { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public DateTime? TurnDueAtUtc { get; private set; }
    public Guid? AssistantTeamMenuOutboxId { get; private set; }
    /// <summary>El menú que se reenvió como recordatorio; solo cuenta si es el que se espera (otra versión no lo limpia).</summary>
    public Guid? AssistantTeamMenuReminderOutboxId { get; private set; }

    protected override bool InAssistantMode => AttentionMode == WhatsAppAttentionMode.Assistant;

    public Guid? AutomaticReplyOutboxId { get; private set; }
    public Guid? WaitingAfterPauseMessageId { get; private set; }
    protected override bool AwaitingAfterPause => WaitingAfterPauseMessageId is not null;

    protected override void ClearPausedReply()
    {
        AutomaticReplyOutboxId = null;
        WaitingAfterPauseMessageId = null;
    }

    /// <summary>Solo la última respuesta automática puede restituir la espera de este chat al vencer sin salir.</summary>
    public void TrackAutomaticReply(Guid outboxId)
    {
        if (outboxId == Guid.Empty || !InAssistantMode || IsTaken || IsResolved) return;
        AutomaticReplyOutboxId = outboxId;
        WaitingAfterPauseMessageId = null;
    }

    /// <summary>La respuesta venció sin salir por una pausa técnica. Quien llama ya comprobó ambas cosas en la cola.</summary>
    public bool RestorePausedReply(Guid inboundId, Guid outboxId, DateTime nowUtc) =>
        AutomaticReplyOutboxId == outboxId && RestoreWait(inboundId, nowUtc);

    /// <summary>La pausa consumió las 24 horas antes de que el asistente pudiera contestar esa entrada.</summary>
    public bool RestoreExpiredInbound(Guid inboundId, DateTime nowUtc) => !IsWindowOpen(nowUtc) && RestoreWait(inboundId, nowUtc);

    private bool RestoreWait(Guid inboundId, DateTime nowUtc)
    {
        if (inboundId == Guid.Empty || !InAssistantMode || IsTaken || IsResolved || AwaitingAfterPause) return false;

        ResumeWaiting(nowUtc);
        AutomaticReplyOutboxId = null;
        WaitingAfterPauseMessageId = inboundId;
        return true;
    }

    // Marcarlo como resuelto también cierra la derivación, aunque nadie lo haya tomado.
    protected override DateTime? DerivedAtUtc => NeedsPersonAtUtc;

    protected override bool IsResolved => ResolvedAtUtc is not null;

    protected override void OnAnsweredFromPhone() => ClearNeedsPerson();

    public void SetInitialAttention(WhatsAppAttentionMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (LastInboundAtUtc is not null || IsAttended) throw new InvalidOperationException("The chat already received attention.");
        AttentionMode = mode;
    }

    public WhatsAppChatModeChange? ChangeAttention(WhatsAppAttentionMode mode, bool pinned, Guid? changedBy, DateTime nowUtc) =>
        UpdateAttention(mode, pinned, WhatsAppChatModeChangeReason.Manual, changedBy, nowUtc);

    private WhatsAppChatModeChange? UpdateAttention(WhatsAppAttentionMode mode, bool pinned, WhatsAppChatModeChangeReason reason,
        Guid? changedBy, DateTime nowUtc)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        RequireUtc(nowUtc);
        Pinned = pinned;
        if (mode == AttentionMode) return null;

        var change = WhatsAppChatModeChange.Create(Id, AttentionMode, mode, reason, changedBy, nowUtc);
        AttentionMode = mode;
        CompleteAssistantTeamMenu();
        TurnDueAtUtc = null;
        AssistantDraftActionId = null;
        ClearAssistantBurst();
        ResolvedAtUtc = null;
        if (mode == WhatsAppAttentionMode.Assistant)
        {
            ReleaseToAssistant();
            ClearNeedsPerson();
        }
        return change;
    }

    public WhatsAppChatModeChange? BeginManualAttention(Guid userId, DateTime nowUtc)
    {
        var change = ChangeAttention(WhatsAppAttentionMode.Person, Pinned, userId, nowUtc);
        InvalidateAssistantDraft();
        ClearNeedsPerson();
        ResolvedAtUtc = null;
        return change;
    }

    /// <summary>
    /// Pasa el chat a un equipo o a una persona: a una persona entra en atención manual igual que «Tomar»; a un equipo, si
    /// venía del Asistente, también cambia a atención manual y empieza la espera de una persona desde este momento.
    /// </summary>
    public WhatsAppChatModeChange? TransferToManualAttention(Guid? teamId, Guid? userId, Guid changedBy, DateTime nowUtc)
    {
        if (changedBy == Guid.Empty) throw new ArgumentException("A user is required.", nameof(changedBy));
        var wasAssistant = AttentionMode == WhatsAppAttentionMode.Assistant;
        Transfer(teamId, userId, nowUtc);
        if (userId is not null)
            return BeginManualAttention(changedBy, nowUtc);
        if (!wasAssistant)
            return null;
        var change = ChangeAttention(WhatsAppAttentionMode.Person, Pinned, changedBy, nowUtc);
        InvalidateAssistantDraft();
        WaitForPerson(nowUtc);
        return change;
    }

    public WhatsAppChatModeChange? ReturnAttention(WhatsAppInboxAttention? settings, DateTime receivedAtUtc)
    {
        RequireUtc(receivedAtUtc);
        if (settings is not { Mode: WhatsAppAttentionMode.Assistant } || AttentionMode == settings.Mode
            || Pinned || NeedsPersonAtUtc is not null || receivedAtUtc <= LastMessageAtUtc
            || !settings.IsReturnDue(LastMessageAtUtc, ResolvedAtUtc, receivedAtUtc))
            return null;

        return UpdateAttention(settings.Mode, pinned: false, WhatsAppChatModeChangeReason.Returned, changedBy: null, receivedAtUtc);
    }

    public WhatsAppChatModeChange? HandoffAttention(WhatsAppNeedsPersonReason reason, DateTime nowUtc, int? replyLimit = null)
    {
        if (AttentionMode != WhatsAppAttentionMode.Assistant) return null;
        var change = UpdateAttention(WhatsAppAttentionMode.Person, Pinned, WhatsAppChatModeChangeReason.Handoff, changedBy: null, nowUtc);
        NeedsPersonAtUtc = nowUtc;
        NeedsPersonReason = reason;
        NeedsPersonReplyLimit = reason is WhatsAppNeedsPersonReason.DailyReplyLimit or WhatsAppNeedsPersonReason.DailyOfferLimit
            ? replyLimit : null;
        WaitForPerson(nowUtc);
        return change;
    }

    public void PinAttention(bool pinned) => Pinned = pinned;

    public void AwaitAssistantTeamMenu(Guid outboxId, bool reminder = false)
    {
        if (outboxId == Guid.Empty || AttentionMode != WhatsAppAttentionMode.Assistant || Inbox != WhatsAppInbox.Customers || IsAttended)
            throw new InvalidOperationException("Only an unattended assistant conversation can wait for a team menu.");
        if (reminder && !AwaitsAssistantTeamMenuReminder)
            throw new InvalidOperationException("Only a menu still waiting and not yet reminded can be sent again.");
        AssistantTeamMenuOutboxId = outboxId;
        AssistantTeamMenuReminderOutboxId = reminder ? outboxId : null;
        TurnDueAtUtc = null;
        ClearAssistantBurst();
    }

    /// <summary>
    /// Espera el menú y todavía no se le recordó: un texto libre lo reenvía una vez. Con el recordatorio ya enviado, el
    /// siguiente texto libre deja de esperar (<see cref="CompleteAssistantTeamMenu"/>) y lo contesta el asistente principal.
    /// </summary>
    public bool AwaitsAssistantTeamMenuReminder =>
        AssistantTeamMenuOutboxId is { } menuId && AssistantTeamMenuReminderOutboxId != menuId;

    public void CompleteAssistantTeamMenu()
    {
        AssistantTeamMenuOutboxId = null;
        AssistantTeamMenuReminderOutboxId = null;
    }

    /// <summary>Sin que nadie lo tome, deja de esperar como al atenderlo: lo próximo que escriba la otra parte empieza otra espera.</summary>
    public void ResolveAttention(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        ResolvedAtUtc ??= nowUtc;
        StopWaiting();
    }

    public void ObserveAttentionInbound(DateTime receivedAtUtc)
    {
        RequireUtc(receivedAtUtc);
        if (ResolvedAtUtc is { } resolved && receivedAtUtc > resolved) ResolvedAtUtc = null;
    }

    public bool ScheduleAttentionTurn(DateTime dueAtUtc)
    {
        RequireUtc(dueAtUtc);
        if (AttentionMode != WhatsAppAttentionMode.Assistant) return false;
        TurnDueAtUtc = dueAtUtc;
        return true;
    }

    public bool IsAttentionTurnCurrent(DateTime dueAtUtc) =>
        AttentionMode == WhatsAppAttentionMode.Assistant && TurnDueAtUtc == dueAtUtc;

    public bool CompleteAttentionTurn(DateTime dueAtUtc)
    {
        if (!IsAttentionTurnCurrent(dueAtUtc)) return false;
        TurnDueAtUtc = null;
        return true;
    }

    private void ClearNeedsPerson()
    {
        NeedsPersonAtUtc = null;
        NeedsPersonReason = null;
        NeedsPersonReplyLimit = null;
    }
}
