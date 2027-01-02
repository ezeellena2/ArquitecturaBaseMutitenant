using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public sealed partial class WhatsAppChat
{
    /// <summary>Cuánto se espera otro mensaje antes de contestar y cuánto puede durar, como mucho, una ráfaga.</summary>
    public static readonly TimeSpan AssistantTurnDebounce = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan AssistantBurstLimit = TimeSpan.FromSeconds(15);
    public const int AssistantTraceParentLength = 55;

    public DateTime? AssistantBurstStartedAtUtc { get; private set; }
    public string? AssistantBurstTraceParent { get; private set; }
    public Guid? AssistantBurstMessageId { get; private set; }
    public Guid? AssistantDraftActionId { get; private set; }

    /// <summary>
    /// La ráfaga pendiente es un ítem del turno del asistente de su organización (ADR 0080): <see cref="Attempts"/> cuenta los
    /// intentos fallidos de la ráfaga en curso y <see cref="NextAttemptAtUtc"/> dice cuándo vence para el turno (nace con
    /// <see cref="TurnDueAtUtc"/>). Una ráfaga que agendó la versión anterior no la tiene: la atiende su sobre (0060).
    /// </summary>
    public int Attempts { get; private set; }

    public DateTime? NextAttemptAtUtc { get; private set; }

    /// <summary>Hay una ráfaga que el turno todavía tiene que atender.</summary>
    public bool HasAssistantBurstDue => AssistantBurstMessageId is not null && NextAttemptAtUtc is not null;

    /// <summary>La reserva para el turno que la procesa: no vuelve a vencer hasta <paramref name="untilUtc"/>.</summary>
    public void ClaimAssistantBurst(DateTime untilUtc)
    {
        RequireUtc(untilUtc);
        if (AssistantBurstMessageId is null || TurnDueAtUtc is null)
            throw new InvalidOperationException("The chat has no pending assistant burst.");
        NextAttemptAtUtc = untilUtc;
    }

    /// <summary>
    /// Anota un intento fallido de la ráfaga que se procesó (<paramref name="messageId"/>, <paramref name="dueAtUtc"/>) y la
    /// próxima vez que vence. Si en el medio llegó otro mensaje, la ráfaga es otra y sigue con sus propios intentos.
    /// </summary>
    public void ScheduleAssistantBurstRetry(Guid messageId, DateTime dueAtUtc, DateTime nextAttemptAtUtc)
    {
        RequireUtc(nextAttemptAtUtc);
        if (!HoldsAssistantBurst(messageId, dueAtUtc)) return;
        Attempts++;
        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    /// <summary>
    /// La ráfaga queda en el chat pero deja de vencer para el turno: el turno la atendió y no había nada que contestar (el
    /// asistente apagado, el menú de equipos pendiente). Como antes con el sobre, no se vuelve a intentar sola.
    /// </summary>
    public void ParkAssistantBurst() => NextAttemptAtUtc = null;

    public void InvalidateAssistantDraft(bool cancelPending = true)
    {
        AssistantDraftActionId = null;
        if (!cancelPending || AttentionMode != WhatsAppAttentionMode.Person) return;
        TurnDueAtUtc = null;
        ClearAssistantBurst();
    }

    public void SetAssistantDraft(Guid actionId)
    {
        if (AttentionMode != WhatsAppAttentionMode.Person || actionId == Guid.Empty)
            throw new InvalidOperationException("Only a manually attended chat can retain a suggested reply.");
        AssistantDraftActionId = actionId;
    }

    public void DeferAssistantBurstUntilTranscribed()
    {
        TurnDueAtUtc = null;
        ClearAssistantBurst();
    }

    public DateTime? ScheduleAssistantBurst(Guid messageId, DateTime nowUtc, string? traceParent, bool manual = false)
    {
        var mode = manual ? WhatsAppAttentionMode.Person : WhatsAppAttentionMode.Assistant;
        if (AttentionMode != mode || !IsWindowOpen(nowUtc)) return null;
        if (messageId == Guid.Empty) throw new ArgumentException("An inbound message is required.", nameof(messageId));
        RequireUtc(nowUtc);
        nowUtc = StoredInstant.Truncate(nowUtc);

        if (TurnDueAtUtc is not { } pending || pending <= nowUtc || AssistantBurstStartedAtUtc is null)
        {
            AssistantBurstStartedAtUtc = nowUtc;
            AssistantBurstTraceParent = traceParent;
        }

        var cappedAtUtc = AssistantBurstStartedAtUtc.Value + AssistantBurstLimit;
        var quietAtUtc = nowUtc + AssistantTurnDebounce;
        var dueAtUtc = quietAtUtc < cappedAtUtc ? quietAtUtc : cappedAtUtc;
        TurnDueAtUtc = dueAtUtc;
        AssistantBurstMessageId = messageId;
        // Cada mensaje nuevo arma otra ráfaga: sus intentos empiezan de cero y vence con ella (ADR 0080).
        Attempts = 0;
        NextAttemptAtUtc = dueAtUtc;
        return dueAtUtc;
    }

    /// <summary>Si la ráfaga pendiente es todavía la de <paramref name="messageId"/> con ese vencimiento, sin mirar quién atiende.</summary>
    public bool HoldsAssistantBurst(Guid messageId, DateTime dueAtUtc) =>
        AssistantBurstMessageId == messageId && TurnDueAtUtc == StoredInstant.Truncate(dueAtUtc);

    public bool IsAssistantBurstCurrent(Guid messageId, DateTime dueAtUtc, bool manual = false) =>
        AttentionMode == (manual ? WhatsAppAttentionMode.Person : WhatsAppAttentionMode.Assistant) &&
        TurnDueAtUtc == StoredInstant.Truncate(dueAtUtc) && AssistantBurstMessageId == messageId;

    public bool CompleteAssistantBurst(Guid messageId, DateTime dueAtUtc, bool manual = false)
    {
        if (!IsAssistantBurstCurrent(messageId, dueAtUtc, manual)) return false;
        TurnDueAtUtc = null;
        ClearAssistantBurst();
        return true;
    }

    private void ClearAssistantBurst()
    {
        AssistantBurstStartedAtUtc = null;
        AssistantBurstTraceParent = null;
        AssistantBurstMessageId = null;
        Attempts = 0;
        NextAttemptAtUtc = null;
    }
}
