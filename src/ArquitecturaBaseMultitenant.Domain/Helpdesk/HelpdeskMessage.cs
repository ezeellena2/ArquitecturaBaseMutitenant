using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Una respuesta dentro del pedido. La autoría local sobrevive a la conciliación con la cuenta de servicio.</summary>
public sealed class HelpdeskMessage : Entity, ITenantOwned, IGrowsWithoutBound
{
    private HelpdeskMessage() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid? AuthorId { get; private set; }
    public Guid? AuthorPeriodId { get; private set; }
    public bool IsJoin { get; private set; }
    public bool FromSupport { get; private set; }
    public long? FactRevision { get; private set; }
    public string? CommentId { get; private set; }
    public Guid? Resolution { get; private set; }
    public bool RequiresReopening { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? EditedAtUtc { get; private set; }
    public string? Text { get; private set; }
    public HelpdeskDeliveryState DeliveryState { get; private set; }

    public static Result<HelpdeskMessage> Reply(HelpdeskRequest request, Guid authorId, Guid periodId,
        string text, DateTime nowUtc) => Outgoing(request, authorId, periodId, text, nowUtc, null);

    /// <summary>El aviso de adhesión no consume parte del límite del texto escrito por la persona.</summary>
    public static Result<HelpdeskMessage> Joined(HelpdeskRequest request, Guid authorId, Guid periodId,
        string prefix, string? text, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Length > TextLimits.ShortName) return RequestErrors.InvalidRequest;
        if (request.Visibility != HelpdeskVisibility.Shared) return HelpdeskRequestErrors.NotFound;
        if (request.Status is not (HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress)
            || request.AuthorId == authorId && request.AuthorPeriodId == periodId)
            return RequestErrors.ConcurrencyConflict;
        return Outgoing(request, authorId, periodId, text, nowUtc, prefix);
    }

    private static Result<HelpdeskMessage> Outgoing(HelpdeskRequest request, Guid authorId, Guid periodId,
        string? text, DateTime nowUtc, string? prefix)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (authorId == Guid.Empty || periodId == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc
            || nowUtc < request.CreatedAtUtc || prefix is null && string.IsNullOrWhiteSpace(text) || text?.Length > TextLimits.LongText)
            return RequestErrors.InvalidRequest;
        if (request.Status == HelpdeskRequestStatus.Deleted) return RequestErrors.ConcurrencyConflict;

        if (prefix is null) request.ScheduleReply(nowUtc);
        else
        {
            // El turno debe enviar el comentario sin reiniciar la conservación del pedido.
            if (request.JiraId is not null && request.DeliveryState == HelpdeskDeliveryState.Delivered)
                request.RetrySync(nowUtc);
            text = string.IsNullOrWhiteSpace(text) ? prefix : $"{prefix}\n{text}";
        }
        return new HelpdeskMessage
        {
            RequestId = request.Id,
            AuthorId = authorId,
            IsJoin = prefix is not null,
            AuthorPeriodId = periodId,
            Text = text,
            CreatedAtUtc = StoredInstant.Truncate(nowUtc),
            DeliveryState = HelpdeskDeliveryState.Pending,
        };
    }

    public static Result<HelpdeskMessage> Confirmation(HelpdeskRequest request, Guid authorId, Guid periodId,
        Guid resolution, bool fixedIssue, string text, DateTime nowUtc, int days)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.CanConfirm(authorId, periodId, resolution, nowUtc, days)) return RequestErrors.ConcurrencyConflict;
        var reply = Reply(request, authorId, periodId, text, nowUtc);
        if (reply.IsFailure) return reply.Error;
        reply.Value.Resolution = resolution;
        reply.Value.RequiresReopening = !fixedIssue;
        request.MarkConfirmed(resolution);
        return reply;
    }

    public static HelpdeskMessage Publish(HelpdeskFact fact, string commentId, string text, DateTime updatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(fact);
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (fact.Kind != HelpdeskFactKind.Reply || fact.WithdrawnAtUtc is not null
            || updatedAtUtc.Kind != DateTimeKind.Utc || updatedAtUtc < fact.OccurredAtUtc)
            throw new ArgumentException("Expected a current reply.", nameof(fact));
        var edited = StoredInstant.Truncate(updatedAtUtc);
        return new HelpdeskMessage
        {
            RequestId = fact.RequestId,
            FactRevision = fact.Revision,
            CommentId = commentId,
            FromSupport = true,
            Text = text,
            CreatedAtUtc = fact.OccurredAtUtc,
            EditedAtUtc = edited > fact.OccurredAtUtc ? edited : null,
            DeliveryState = HelpdeskDeliveryState.Delivered,
        };
    }

    public bool SyncText(string? text, DateTime updatedAtUtc)
    {
        if (!FromSupport || updatedAtUtc.Kind != DateTimeKind.Utc) return false;
        var edited = StoredInstant.Truncate(updatedAtUtc);
        var previous = EditedAtUtc ?? CreatedAtUtc;
        if (edited < previous || edited == previous && text is not null || Text == text && edited == previous) return false;
        Text = text;
        EditedAtUtc = edited;
        return true;
    }

    // El envío queda dudoso antes de salir. Ni un 404 ni un corte permiten repetirlo.
    public bool BeginPost()
    {
        if (FromSupport || AuthorId is null || RequiresReopening || DeliveryState != HelpdeskDeliveryState.Pending)
            return false;
        DeliveryState = HelpdeskDeliveryState.Uncertain;
        return true;
    }

    public bool Acknowledge(Guid messageId, string commentId)
    {
        if (messageId != Id || FromSupport || string.IsNullOrWhiteSpace(commentId)
            || DeliveryState != HelpdeskDeliveryState.Uncertain) return false;
        CommentId = commentId;
        DeliveryState = HelpdeskDeliveryState.Delivered;
        return true;
    }

    // Solo el intento que no llegó a publicar puede devolver la marca a pendientes.
    public void DeferUnsent(Guid messageId)
    {
        if (!FromSupport && Id == messageId && DeliveryState == HelpdeskDeliveryState.Uncertain && CommentId is null)
            DeliveryState = HelpdeskDeliveryState.Pending;
    }

    public void MarkReopened() => RequiresReopening = false;
}
