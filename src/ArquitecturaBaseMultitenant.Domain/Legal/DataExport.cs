using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Legal;

/// <summary>Pedido privado. La cola reintenta la preparación. Solo la primera publicación para un pedido vigente crea un vínculo.</summary>
public sealed class DataExport : Entity
{
    public const int RecipientKeyLength = 64;

    private DataExport() { }

    public Guid UserId { get; private set; }
    /// <summary>Vincula el método y el correo aceptados solo mientras se prepara la copia.</summary>
    public string? RecipientKey { get; private set; }
    public DataExportState State { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime? ReadyAtUtc { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public Guid? FileId { get; private set; }

    public static DataExport Request(Guid userId, string recipientKey, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user is required.", nameof(userId));
        RequireUtc(nowUtc);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientKey);
        return new DataExport { UserId = userId, RecipientKey = recipientKey, State = DataExportState.Queued, RequestedAtUtc = nowUtc };
    }

    public bool TryReconfirm(string recipientKey)
    {
        if (State is not (DataExportState.Queued or DataExportState.Processing)) return false;
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientKey);
        RecipientKey = recipientKey;
        return true;
    }

    public bool TryStart()
    {
        if (State is not (DataExportState.Queued or DataExportState.Processing)) return false;
        State = DataExportState.Processing;
        return true;
    }

    public void Fail()
    {
        if (State is DataExportState.Queued or DataExportState.Processing)
        {
            RecipientKey = null;
            State = DataExportState.Failed;
        }
    }

    public bool TryComplete(Guid fileId, DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (State != DataExportState.Processing) return false;
        RecipientKey = null;
        FileId = fileId;
        ReadyAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddHours(48);
        State = DataExportState.Ready;
        return true;
    }

    public void Revoke()
    {
        RecipientKey = null;
        State = DataExportState.Revoked;
    }

    public Error? DownloadError(DateTime nowUtc) => State switch
    {
        DataExportState.Revoked => DataExportErrors.NotFound,
        DataExportState.Failed => DataExportErrors.Failed,
        DataExportState.Ready when ExpiresAtUtc <= nowUtc => DataExportErrors.Expired,
        DataExportState.Ready when FileId is not null && ExpiresAtUtc > nowUtc => null,
        _ => DataExportErrors.NotReady,
    };

    public Guid? DetachExpiredFile(DateTime nowUtc)
    {
        if (State != DataExportState.Revoked && !(ExpiresAtUtc <= nowUtc)) return null;
        var fileId = FileId;
        FileId = null;
        return fileId;
    }

    private static void RequireUtc(DateTime instantUtc)
    {
        if (instantUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The instant must be UTC.", nameof(instantUtc));
    }
}
