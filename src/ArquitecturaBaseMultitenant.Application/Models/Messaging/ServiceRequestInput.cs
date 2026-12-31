namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Entrada del canal de Plataforma, identificada por el mensaje recibido. Solo una elección explícita permite
/// iniciar. Sin CanAdvance solo se puede reconocer y proteger un recorrido previo, nunca modificarlo ni responder.
/// El destinatario y sus permisos se vuelven a comprobar al entregar.
/// </summary>
public sealed record ServiceRequestInput(Guid MessageId, Guid ChannelId, Guid ChatId, DateTime OccurredAtUtc,
    Guid? UserId, Guid? MethodId, DateTime? VerifiedAtUtc, bool Start, bool CanAdvance, string? ReplyId,
    string? EncryptedText, string? ContentType, string? MediaId, string? MediaMimeType, string? MediaSha256)
{
    public override string ToString() => nameof(ServiceRequestInput);
}
