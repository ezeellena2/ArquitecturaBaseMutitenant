using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Separa una falla de una propuesta de mejora al crear y clasificar el pedido.</summary>
public enum HelpdeskRequestType { Problem, Improvement }

public enum HelpdeskRequestOrigin { Web, Assistant, WhatsApp, Mcp }

public enum HelpdeskDeliveryState { Pending, Uncertain, Delivered, Stopped }

/// <summary>
/// Pedido privado de la organización. El estado que ve la persona es independiente del envío a Jira.
/// El plazo de conservación avanza con los cambios de estado y las respuestas.
/// </summary>
public sealed class HelpdeskRequest : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
{
    public const int TitleMaxLength = 120;

    // Solo entre el historial completo y el estado del mismo corte, bajo el bloqueo del pedido.
    private DateTime? _newResolutionAtUtc;

    private HelpdeskRequest() { }

    public Guid TenantId { get; private set; }
    public Guid? AuthorId { get; private set; }
    public Guid? AuthorPeriodId { get; private set; }
    public Guid? CredentialId { get; private set; }
    public HelpdeskRequestOrigin Origin { get; private set; }
    public HelpdeskRequestType Type { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public HelpdeskVisibility Visibility { get; private set; }
    public string? Screen { get; private set; }
    public string? ScreenPath { get; private set; }
    public string? LastTraceId { get; private set; }
    public string? ApiVersion { get; private set; }
    public HelpdeskRequestStatus Status { get; private set; } = HelpdeskRequestStatus.Received;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime StatusChangedAtUtc { get; private set; }
    public DateTime LastChangedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public HelpdeskDeliveryState DeliveryState { get; private set; } = HelpdeskDeliveryState.Pending;
    public string? JiraId { get; private set; }
    public string? JiraKey { get; private set; }
    public DateTime? JiraUpdatedAtUtc { get; private set; }
    public DateTime? RefreshPendingSinceUtc { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public DateTime? FirstMissingAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public int Revision { get; private set; } = 1;
    public long ConversationRevision { get; private set; }
    public Guid Episode { get; private set; }
    public Guid? Resolution { get; private set; }
    public Guid? ConfirmedResolution { get; private set; }

    public bool CanConfirm(Guid authorId, Guid periodId, Guid resolution, DateTime nowUtc, int days) =>
        Type == HelpdeskRequestType.Problem && Status == HelpdeskRequestStatus.Resolved
        && AuthorId == authorId && AuthorPeriodId == periodId && authorId != Guid.Empty && periodId != Guid.Empty
        && Resolution == resolution && resolution != Guid.Empty && ConfirmedResolution != resolution
        && days is >= HelpdeskSettingsLimits.MinConfirmationDays and <= HelpdeskSettingsLimits.MaxConfirmationDays
        && nowUtc.Kind == DateTimeKind.Utc && ClosedAtUtc is { } closed && nowUtc >= closed
        && nowUtc - closed < TimeSpan.FromDays(days);

    internal void MarkConfirmed(Guid resolution) => ConfirmedResolution = resolution;

    internal void ScheduleReply(DateTime nowUtc)
    {
        var instant = StoredInstant.Truncate(nowUtc);
        if (instant > LastChangedAtUtc) LastChangedAtUtc = instant;
        if (JiraId is not null && DeliveryState == HelpdeskDeliveryState.Delivered) Revise(instant);
    }

    /// <summary>Se llama bajo el bloqueo del pedido, una vez por cambio externo distinto, en orden de ocurrencia.</summary>
    public HelpdeskFact RecordFact(HelpdeskFactKind kind, string sourceId, DateTime occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (occurredAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Expected UTC.", nameof(occurredAtUtc));

        if (Episode == Guid.Empty) Episode = Id;
        if (kind == HelpdeskFactKind.Reopening)
        {
            Episode = Guid.CreateVersion7();
            Resolution = null;
            _newResolutionAtUtc = null;
        }
        ConversationRevision++;
        var fact = HelpdeskFact.Create(this, kind, sourceId, occurredAtUtc);
        if (kind == HelpdeskFactKind.Resolution)
        {
            Resolution = fact.Id;
            _newResolutionAtUtc = fact.OccurredAtUtc;
        }
        if (fact.OccurredAtUtc > LastChangedAtUtc) LastChangedAtUtc = fact.OccurredAtUtc;
        return fact;
    }

    public uint Version { get; private set; }

    public static Result<HelpdeskRequest> Create(Guid authorId, Guid authorPeriodId, HelpdeskRequestOrigin origin,
        HelpdeskRequestType type, string title, string description, HelpdeskVisibility visibility, DateTime nowUtc,
        string? screen = null, string? screenPath = null, string? lastTraceId = null, string? apiVersion = null)
    {
        if (authorId == Guid.Empty || authorPeriodId == Guid.Empty
            || origin is not (HelpdeskRequestOrigin.Web or HelpdeskRequestOrigin.Assistant or HelpdeskRequestOrigin.WhatsApp)
            || !Enum.IsDefined(visibility) || visibility == HelpdeskVisibility.Private && origin != HelpdeskRequestOrigin.Web)
            return RequestErrors.InvalidRequest;

        return Receive(authorId, authorPeriodId, null, origin, type, title, description, visibility, nowUtc,
            screen, screenPath, lastTraceId, apiVersion);
    }

    /// <summary>Solo para el alta guiada de Plataforma con borrador confirmado. El origen genérico sigue sin conceder privacidad.</summary>
    public static Result<HelpdeskRequest> CreateFromPlatformChat(Guid authorId, Guid authorPeriodId, Guid confirmedDraftId,
        HelpdeskRequestType type, string title, string description, HelpdeskVisibility visibility, DateTime nowUtc, string? apiVersion)
    {
        if (authorId == Guid.Empty || authorPeriodId == Guid.Empty || confirmedDraftId == Guid.Empty || !Enum.IsDefined(visibility))
            return RequestErrors.InvalidRequest;

        return Receive(authorId, authorPeriodId, null, HelpdeskRequestOrigin.WhatsApp, type, title, description, visibility,
            nowUtc, null, null, null, apiVersion);
    }

    public static Result<HelpdeskRequest> CreateForIntegration(Guid credentialId, HelpdeskRequestType type,
        string title, string description, DateTime nowUtc, string? apiVersion = null)
    {
        if (credentialId == Guid.Empty) return RequestErrors.InvalidRequest;

        return Receive(null, null, credentialId, HelpdeskRequestOrigin.Mcp, type, title, description,
            HelpdeskVisibility.Shared, nowUtc, null, null, null, apiVersion);
    }

    public HelpdeskRequestScope GetScope() => new(TenantId, AuthorId, AuthorPeriodId, Visibility, Status);

    /// <summary>Reserva breve del turno. Si se corta la copia, la fila vuelve a estar disponible al vencer.</summary>
    public void ClaimSync(DateTime claimedUntilUtc) => NextAttemptAtUtc = StoredInstant.Truncate(claimedUntilUtc);

    /// <summary>Solo el dueño de este reclamo puede terminarlo. La espera técnica no cuenta como rechazo de Jira.</summary>
    public void SettleSync(DateTime claimedUntilUtc, DateTime? retryAtUtc)
    {
        if (NextAttemptAtUtc == claimedUntilUtc)
            NextAttemptAtUtc = retryAtUtc is { } dueUtc ? StoredInstant.Truncate(dueUtc) : null;
    }

    /// <summary>La baja de cuenta no borra el pedido ni permite despachar lo que todavía no salió.</summary>
    public void RemoveAuthor()
    {
        if (AuthorId is null) return;
        AuthorId = null;
        AuthorPeriodId = null;
        if (JiraId is null) DeliveryState = HelpdeskDeliveryState.Stopped;
        Revise(LastChangedAtUtc);
    }

    public void RetrySync(DateTime dueUtc) => NextAttemptAtUtc = StoredInstant.Truncate(dueUtc);

    // Si se pierde el acuse del alta, el próximo turno busca por identidad antes de volver a emitir.
    public bool BeginDelivery(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || DeliveryState != HelpdeskDeliveryState.Pending || JiraId is not null
            || AuthorId is null && CredentialId is null) return false;
        DeliveryState = HelpdeskDeliveryState.Uncertain;
        FirstMissingAtUtc = null;
        Revision++;
        return true;
    }

    public bool ConfirmMissing(DateTime nowUtc)
    {
        if (DeliveryState != HelpdeskDeliveryState.Uncertain || JiraId is not null) return false;
        FirstMissingAtUtc ??= StoredInstant.Truncate(nowUtc);
        if (nowUtc < FirstMissingAtUtc.Value.AddMinutes(5))
        {
            NextAttemptAtUtc = FirstMissingAtUtc.Value.AddMinutes(5);
            return false;
        }
        FirstMissingAtUtc = null;
        DeliveryState = HelpdeskDeliveryState.Pending;
        Revise(StoredInstant.Truncate(nowUtc));
        return true;
    }

    public void DeferDelivery(DateTime dueUtc, bool rejected)
    {
        if (JiraId is not null || DeliveryState == HelpdeskDeliveryState.Stopped) return;
        if (rejected) Attempts++;
        DeliveryState = Attempts >= 5 ? HelpdeskDeliveryState.Stopped : HelpdeskDeliveryState.Pending;
        Revise(Attempts >= 5 ? LastChangedAtUtc : StoredInstant.Truncate(dueUtc));
    }

    /// <summary>Ni una baja ni una relectura que ya esté en curso se pueden convertir en un nuevo envío.</summary>
    public bool CanIntervene() =>
        Status != HelpdeskRequestStatus.Deleted && RefreshPendingSinceUtc is null
        && (AuthorId is not null || CredentialId is not null)
        && (DeliveryState == HelpdeskDeliveryState.Stopped || JiraId is null && DeliveryState == HelpdeskDeliveryState.Uncertain);

    public bool ResolveDelivery(string jiraId, string jiraKey, DateTime nowUtc)
    {
        if (!CanIntervene() || JiraId is not null || nowUtc.Kind != DateTimeKind.Utc
            || string.IsNullOrWhiteSpace(jiraId) || string.IsNullOrWhiteSpace(jiraKey)) return false;
        DeliveryState = HelpdeskDeliveryState.Uncertain;
        return LinkTicket(jiraId, jiraKey, nowUtc);
    }

    /// <summary>Con vínculo solo relee. Sin él vuelve a comprobar la ausencia antes de permitir otra alta.</summary>
    public bool ResumeDelivery(DateTime nowUtc)
    {
        if (!CanIntervene() || DeliveryState != HelpdeskDeliveryState.Stopped || nowUtc.Kind != DateTimeKind.Utc)
            return false;
        if (JiraId is not null) return RequestRefresh(nowUtc);
        Attempts = 0;
        FirstMissingAtUtc = null;
        DeliveryState = HelpdeskDeliveryState.Uncertain;
        Revise(StoredInstant.Truncate(nowUtc));
        return true;
    }

    public void StopDelivery()
    {
        if (JiraId is not null || DeliveryState == HelpdeskDeliveryState.Stopped) return;
        DeliveryState = HelpdeskDeliveryState.Stopped;
        Revise(LastChangedAtUtc);
    }

    /// <summary>Una señal pudo adelantarse al vínculo. Al crearlo siempre se debe releer.</summary>
    public bool LinkTicket(string jiraId, string jiraKey, DateTime nowUtc)
    {
        if (JiraId is not null || DeliveryState == HelpdeskDeliveryState.Stopped || nowUtc.Kind != DateTimeKind.Utc
            || string.IsNullOrWhiteSpace(jiraId) || string.IsNullOrWhiteSpace(jiraKey)) return false;

        FirstMissingAtUtc = null;
        JiraId = jiraId;
        JiraKey = jiraKey;
        DeliveryState = HelpdeskDeliveryState.Delivered;
        return RequestRefresh(nowUtc);
    }

    /// <summary>La cuenta se dio de baja mientras Jira creaba el ticket. La baja frenó la entrega, pero el ticket existe.</summary>
    public bool KeepCreatedTicket(string jiraId, string jiraKey, DateTime nowUtc)
    {
        if (JiraId is not null || AuthorId is not null || CredentialId is not null
            || DeliveryState != HelpdeskDeliveryState.Stopped) return false;
        DeliveryState = HelpdeskDeliveryState.Uncertain;
        return LinkTicket(jiraId, jiraKey, nowUtc);
    }

    public bool RequestRefresh(DateTime nowUtc)
    {
        if (JiraId is null || RefreshPendingSinceUtc is not null || Status == HelpdeskRequestStatus.Deleted
            || nowUtc.Kind != DateTimeKind.Utc) return false;

        RefreshPendingSinceUtc = StoredInstant.Truncate(nowUtc);
        Revise(RefreshPendingSinceUtc.Value);
        return true;
    }

    /// <summary>Un 404, la pérdida de permiso o un rechazo no prueban eliminación. Se conserva el último estado confirmado.</summary>
    public void MarkInaccessible()
    {
        if (JiraId is null || Status == HelpdeskRequestStatus.Deleted
            || DeliveryState == HelpdeskDeliveryState.Stopped && RefreshPendingSinceUtc is null) return;
        DeliveryState = HelpdeskDeliveryState.Stopped;
        RefreshPendingSinceUtc = null;
        Revise(LastChangedAtUtc);
    }

    /// <summary>Solo para una lectura verificada del ticket vinculado. Devuelve si cambió el estado visible.</summary>
    public bool ApplyStatus(HelpdeskRequestStatus status, DateTime jiraUpdatedAtUtc)
    {
        if (!Enum.IsDefined(status) || status == HelpdeskRequestStatus.Deleted) return false;
        return ApplyChange(status, jiraUpdatedAtUtc);
    }

    /// <summary>Exige una confirmación de eliminación independiente de la lectura del estado.</summary>
    public bool ConfirmDeletion(DateTime jiraUpdatedAtUtc) => ApplyChange(HelpdeskRequestStatus.Deleted, jiraUpdatedAtUtc);

    private bool ApplyChange(HelpdeskRequestStatus status, DateTime jiraUpdatedAtUtc)
    {
        var resolutionAtUtc = _newResolutionAtUtc;
        _newResolutionAtUtc = null;
        if (JiraId is null || Status == HelpdeskRequestStatus.Deleted || jiraUpdatedAtUtc.Kind != DateTimeKind.Utc)
            return false;

        var changedAtUtc = StoredInstant.Truncate(jiraUpdatedAtUtc);
        if (changedAtUtc < CreatedAtUtc || changedAtUtc < JiraUpdatedAtUtc) return false;
        if (changedAtUtc == JiraUpdatedAtUtc && (status != Status
            || RefreshPendingSinceUtc is null && DeliveryState == HelpdeskDeliveryState.Delivered)) return false;

        JiraUpdatedAtUtc = changedAtUtc;
        DeliveryState = HelpdeskDeliveryState.Delivered;
        RefreshPendingSinceUtc = null;
        Revise(LastChangedAtUtc);

        // Jira también actualiza el ticket al comentar. Solo un cierre nuevo reinicia el plazo.
        if (status == HelpdeskRequestStatus.Resolved && resolutionAtUtc is { } closedAtUtc
            && closedAtUtc >= StatusChangedAtUtc && closedAtUtc <= changedAtUtc)
            changedAtUtc = closedAtUtc;
        else if (Status == status) return false;

        Status = status;
        StatusChangedAtUtc = changedAtUtc;
        if (changedAtUtc > LastChangedAtUtc) LastChangedAtUtc = changedAtUtc;
        ClosedAtUtc = status is HelpdeskRequestStatus.Resolved or HelpdeskRequestStatus.Deleted ? changedAtUtc : null;
        return true;
    }

    private void Revise(DateTime readyAtUtc)
    {
        Revision++;
        NextAttemptAtUtc = readyAtUtc;
    }

    private static Result<HelpdeskRequest> Receive(Guid? authorId, Guid? authorPeriodId, Guid? credentialId,
        HelpdeskRequestOrigin origin, HelpdeskRequestType type, string title, string description,
        HelpdeskVisibility visibility, DateTime nowUtc, string? screen, string? screenPath, string? lastTraceId,
        string? apiVersion)
    {
        if (!Enum.IsDefined(type) || nowUtc.Kind != DateTimeKind.Utc
            || string.IsNullOrWhiteSpace(title) || title.Length > TitleMaxLength
            || string.IsNullOrWhiteSpace(description) || description.Length > TextLimits.LongText)
            return RequestErrors.InvalidRequest;

        var createdAtUtc = StoredInstant.Truncate(nowUtc);
        return new HelpdeskRequest
        {
            AuthorId = authorId,
            AuthorPeriodId = authorPeriodId,
            CredentialId = credentialId,
            Origin = origin,
            Type = type,
            Title = title,
            Description = description,
            Visibility = visibility,
            Screen = screen,
            ScreenPath = screenPath,
            LastTraceId = lastTraceId,
            ApiVersion = apiVersion,
            CreatedAtUtc = createdAtUtc,
            NextAttemptAtUtc = createdAtUtc,
            StatusChangedAtUtc = createdAtUtc,
            LastChangedAtUtc = createdAtUtc,
        };
    }
}
