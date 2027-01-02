using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Un permiso de carga por intento. La cadena conserva al titular y permite recuperar la última renovación.</summary>
public sealed class HelpdeskVideoGrant : Entity, ITenantOwned
{
    public const string Use = "helpdesk:video";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private HelpdeskVideoGrant() { }
    private HelpdeskVideoGrant(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid ChainId { get; private set; }
    public long Revision { get; private set; }
    public long ByteLength { get; private set; }
    /// <summary>Formato que se va a subir. El archivo terminado siempre es MP4.</summary>
    public string MediaType { get; private set; } = FileMediaTypes.VideoMp4;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public Guid? CompletedFileId { get; private set; }
    public bool Consumed { get; private set; }

    public void Revoke(bool forgetAccount)
    {
        PeriodId = Guid.Empty;
        if (forgetAccount) UserId = Guid.Empty;
    }

    public static HelpdeskVideoGrant Create(Guid id, Guid userId, Guid periodId, long byteLength, DateTime createdAtUtc,
        DateTime expiresAtUtc, HelpdeskVideoGrant? previous, string mediaType = FileMediaTypes.VideoMp4)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user is required.", nameof(userId));
        if (periodId == Guid.Empty) throw new ArgumentException("An active period is required.", nameof(periodId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(byteLength);
        if (!FileMediaTypes.ConvertibleVideos.Contains(mediaType)) throw new ArgumentException("An accepted video type is required.", nameof(mediaType));
        if (createdAtUtc.Kind != DateTimeKind.Utc || expiresAtUtc.Kind != DateTimeKind.Utc || expiresAtUtc <= createdAtUtc)
            throw new ArgumentException("An ordered UTC window is required.", nameof(expiresAtUtc));
        if (previous is not null && (previous.Id == id || previous.UserId != userId || previous.PeriodId != periodId
            || previous.ByteLength != byteLength || previous.MediaType != mediaType || previous.ExpiresAtUtc > createdAtUtc || !previous.Retained(createdAtUtc)
            || previous.CompletedFileId.HasValue || previous.Consumed))
            throw new ArgumentException("Cannot renew this video grant.", nameof(previous));

        return new HelpdeskVideoGrant(id)
        {
            UserId = userId,
            PeriodId = periodId,
            ChainId = previous?.ChainId ?? id,
            Revision = previous is null ? 0 : checked(previous.Revision + 1),
            ByteLength = byteLength,
            MediaType = mediaType,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = expiresAtUtc,
        };
    }

    public bool Retained(DateTime nowUtc) => nowUtc.Kind == DateTimeKind.Utc && nowUtc - ExpiresAtUtc < Retention;

    public void Complete(Guid fileId)
    {
        if (fileId == Guid.Empty) throw new ArgumentException("A verified file is required.", nameof(fileId));
        if (Consumed || CompletedFileId.HasValue) throw new InvalidOperationException("This grant is sealed.");
        CompletedFileId = fileId;
    }

    /// <summary>El vínculo pasa al pedido en la misma transacción. La reserva sigue contando para el cupo.</summary>
    public Guid? Consume(DateTime nowUtc)
    {
        if (!Retained(nowUtc) || CompletedFileId is not { } fileId || Consumed) return null;
        CompletedFileId = null;
        Consumed = true;
        return fileId;
    }
}
