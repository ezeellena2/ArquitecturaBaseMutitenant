using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public enum WhatsAppChatFileLinkState { Pending, Retrying, Stored, Failed, Skipped }

/// <summary>
/// Vínculo del mensaje con el único registro de archivos del núcleo. Mientras espera su descarga, es un ítem del turno de su
/// organización (ADR 0080): <see cref="Attempts"/> cuenta los intentos fallidos y <see cref="NextAttemptAtUtc"/> dice cuándo
/// vuelve a vencer. Un vínculo que escribió la versión anterior no la tiene y vence desde que llegó (0060).
/// </summary>
public abstract class WhatsAppChatFileBase : Entity
{
    public const long MaxBytes = 100_000_000;

    public Guid ChatId { get; private set; }
    public Guid MessageId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? FileId { get; private set; }
    public string? MetaMediaId { get; private set; }
    public string? MediaType { get; private set; }
    public string? Sha256 { get; private set; }
    public string? DeclaredFileName { get; private set; }
    public WhatsAppChatFileLinkState State { get; private set; }
    public int Attempts { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }

    public bool CanDownload => State is WhatsAppChatFileLinkState.Pending or WhatsAppChatFileLinkState.Retrying;

    protected void Initialize(WhatsAppChatMessageBase message, string? mediaId, string? mediaType, string? sha256, string? declaredFileName)
    {
        ChatId = message.ChatId;
        MessageId = message.Id;
        CreatedAtUtc = message.CreatedAtUtc;
        State = mediaId is null ? WhatsAppChatFileLinkState.Skipped : WhatsAppChatFileLinkState.Pending;
        if (mediaId is null) return;
        NextAttemptAtUtc = message.CreatedAtUtc;
        MetaMediaId = mediaId;
        MediaType = mediaType;
        Sha256 = sha256;
        DeclaredFileName = declaredFileName;
    }

    protected void InitializeOutbound(WhatsAppChatMessageBase message, Guid fileId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(fileId, Guid.Empty);
        Initialize(message, null, null, null, null);
        FileId = fileId;
        State = WhatsAppChatFileLinkState.Stored;
    }

    /// <summary>Lo reserva para el turno que lo procesa: no vuelve a vencer hasta <paramref name="untilUtc"/>.</summary>
    public void Claim(DateTime untilUtc)
    {
        if (!CanDownload) throw new InvalidOperationException("The chat file is not awaiting download.");
        NextAttemptAtUtc = untilUtc;
    }

    /// <summary>Anota un intento fallido y la próxima vez que vence.</summary>
    public void ScheduleRetry(DateTime nextAttemptAtUtc)
    {
        if (!CanDownload) return;
        State = WhatsAppChatFileLinkState.Retrying;
        Attempts++;
        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    public void Fail()
    {
        if (!CanDownload) return;
        State = WhatsAppChatFileLinkState.Failed;
        ClearDownloadMetadata();
    }

    public void Skip()
    {
        if (!CanDownload) return;
        State = WhatsAppChatFileLinkState.Skipped;
        ClearDownloadMetadata();
    }

    public void Store(Guid fileId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(fileId, Guid.Empty);
        if (!CanDownload) throw new InvalidOperationException("The chat file is not awaiting download.");
        FileId = fileId;
        State = WhatsAppChatFileLinkState.Stored;
        ClearDownloadMetadata();
    }

    private void ClearDownloadMetadata()
    {
        NextAttemptAtUtc = null;
        MetaMediaId = null;
        MediaType = null;
        Sha256 = null;
        DeclaredFileName = null;
    }
}
