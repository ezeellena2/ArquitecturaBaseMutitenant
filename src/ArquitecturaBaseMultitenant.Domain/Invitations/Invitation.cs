using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Invitations;

/// <summary>Invitación privada, de un solo uso. Conserva hashes y nunca el token enviado al destinatario.</summary>
public sealed class Invitation : Entity, ITenantOwned, IAuditable
{
    private Invitation()
    {
        Destination = null!;
        Channel = string.Empty;
        TokenHash = string.Empty;
    }

    public Guid TenantId { get; private set; }
    public Guid MemberId { get; private set; }
    public Guid? InviterUserId { get; private set; }
    public Guid? InviterIntegrationCredentialId { get; private set; }
    /// <summary>El correo o el teléfono invitado: lo que hay que probar para aceptarla.</summary>
    [NotAudited]
    public InvitationIdentity Destination { get; private set; }
    public string Channel { get; private set; }
    [NotAudited]
    public string TokenHash { get; private set; }
    public InvitationStatus Status { get; private set; }
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? AcceptedAtUtc { get; private set; }
    public Guid? AcceptedByUserId { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    [NotAudited]
    public string? BootstrapNonceHash { get; private set; }
    /// <summary>Cuándo quedó en la auditoría que venció sin aceptarse. Es técnico: la entrada lleva su propia fecha.</summary>
    [NotAudited]
    public DateTime? ExpiryRecordedAtUtc { get; private set; }
    /// <summary>
    /// Quién confirmó que la persona aceptó recibir mensajes por WhatsApp, al cargar su teléfono (179); nulo en las de correo
    /// y en las anteriores.
    /// </summary>
    public Guid? ConsentConfirmedByUserId { get; private set; }
    public DateTime? ConsentConfirmedAtUtc { get; private set; }
    /// <summary>
    /// El mensaje de la cola que la lleva (B6): el estado de entrega no se guarda, sale de la cola al leer. Nulo en las
    /// anteriores, que se leen como enviadas. Es técnico, no se audita.
    /// </summary>
    [NotAudited]
    public Guid? OutboxMessageId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static Invitation Issue(Guid memberId, Guid? inviterUserId, InvitationIdentity destination, string channel,
        string tokenHash, DateTime nowUtc, TimeSpan lifetime, InvitationConsent? consent = null,
        Guid? inviterIntegrationCredentialId = null)
    {
        if (memberId == Guid.Empty) throw new ArgumentException("A member ID is required.", nameof(memberId));
        if (inviterUserId == Guid.Empty || inviterIntegrationCredentialId == Guid.Empty
            || inviterUserId.HasValue == inviterIntegrationCredentialId.HasValue)
            throw new ArgumentException("Exactly one inviter is required.", nameof(inviterUserId));
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        RequireUtc(nowUtc);

        return new Invitation
        {
            MemberId = memberId,
            InviterUserId = inviterUserId,
            InviterIntegrationCredentialId = inviterIntegrationCredentialId,
            Destination = destination,
            Channel = channel,
            TokenHash = tokenHash,
            Status = InvitationStatus.Pending,
            IssuedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc + lifetime,
            ConsentConfirmedByUserId = consent?.ConfirmedByUserId,
            ConsentConfirmedAtUtc = consent?.ConfirmedAtUtc,
        };
    }

    /// <summary>
    /// Anota, al emitirla, el mensaje de la cola que la lleva. Una sola vez y solo pendiente: reenviar emite otra invitación
    /// con su propio mensaje.
    /// </summary>
    public void AttachOutboxMessage(Guid outboxMessageId)
    {
        if (outboxMessageId == Guid.Empty) throw new ArgumentException("An outbox message ID is required.", nameof(outboxMessageId));
        if (Status != InvitationStatus.Pending || OutboxMessageId is not null)
            throw new InvalidOperationException("Only a new pending invitation takes its outbox message.");
        OutboxMessageId = outboxMessageId;
    }

    /// <summary>El consentimiento que guarda, para conservarlo en la invitación que la reemplaza al reenviarla.</summary>
    public InvitationConsent? GetConsent() => ConsentConfirmedByUserId is { } confirmedBy && ConsentConfirmedAtUtc is { } confirmedAt
        ? new InvitationConsent(confirmedBy, confirmedAt) : null;

    public Result CheckToken(string tokenHash, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        RequireUtc(nowUtc);
        if (!HashEquals(TokenHash, tokenHash)) return InvitationErrors.Invalid;
        return CheckPending(nowUtc);
    }

    public Result Accept(Guid userId, string tokenHash, DateTime nowUtc, string? bootstrapNonceHash = null)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user ID is required.", nameof(userId));
        var checkedToken = CheckToken(tokenHash, nowUtc);
        if (checkedToken.IsFailure) return checkedToken;

        Status = InvitationStatus.Accepted;
        AcceptedAtUtc = nowUtc;
        AcceptedByUserId = userId;
        BootstrapNonceHash = bootstrapNonceHash;
        return Result.Success();
    }

    public Result CheckPending(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (Status == InvitationStatus.Accepted) return InvitationErrors.AlreadyUsed;
        if (Status == InvitationStatus.Revoked) return InvitationErrors.Invalid;
        return nowUtc >= ExpiresAtUtc ? InvitationErrors.Expired : Result.Success();
    }

    /// <summary>El caso de uso llama sólo después de consumir el código del mismo correo.</summary>
    public Result AcceptVerifiedEmail(Guid userId, Email verifiedEmail, DateTime nowUtc) =>
        AcceptVerified(userId, InvitationIdentity.ForEmail(verifiedEmail), nowUtc);

    /// <summary>El caso de uso llama sólo después de consumir el código del mismo teléfono (decisión 11 de la E11).</summary>
    public Result AcceptVerifiedPhone(Guid userId, PhoneNumber verifiedPhone, DateTime nowUtc) =>
        AcceptVerified(userId, InvitationIdentity.ForPhone(verifiedPhone), nowUtc);

    private Result AcceptVerified(Guid userId, InvitationIdentity verified, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user ID is required.", nameof(userId));
        if (Destination != verified) return InvitationErrors.WrongAccount;
        var pending = CheckPending(nowUtc);
        if (pending.IsFailure) return pending;
        Status = InvitationStatus.Accepted;
        AcceptedAtUtc = nowUtc;
        AcceptedByUserId = userId;
        return Result.Success();
    }

    public bool CanBootstrap(string nonceHash, DateTime nowUtc)
        => CanBootstrap(Status, AcceptedAtUtc, BootstrapNonceHash, nonceHash, nowUtc);

    public static bool CanBootstrap(InvitationStatus status, DateTime? acceptedAtUtc, string? expectedNonceHash,
        string nonceHash, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(nonceHash);
        RequireUtc(nowUtc);
        return status == InvitationStatus.Accepted && acceptedAtUtc is { } acceptedAt
            && nowUtc >= acceptedAt && nowUtc < acceptedAt.AddMinutes(5)
            && expectedNonceHash is { } expectedHash && HashEquals(expectedHash, nonceHash);
    }

    public Result Revoke(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (Status == InvitationStatus.Accepted) return InvitationErrors.AlreadyUsed;
        Status = InvitationStatus.Revoked;
        RevokedAtUtc ??= nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Venció sin aceptarse y todavía no quedó en la auditoría: estaba pendiente al vencer, aunque después se la haya revocado
    /// (reenviarla la revoca).
    /// </summary>
    public bool HasUnrecordedExpiry(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (ExpiryRecordedAtUtc is not null || nowUtc < ExpiresAtUtc) return false;
        return Status switch
        {
            InvitationStatus.Pending => true,
            InvitationStatus.Revoked => RevokedAtUtc is { } revokedAtUtc && revokedAtUtc >= ExpiresAtUtc,
            _ => false,
        };
    }

    /// <summary>
    /// Deja constancia, una sola vez, de que venció sin aceptarse (<see cref="HasUnrecordedExpiry"/>). No cambia el estado:
    /// «vencida» sigue saliendo de la fecha.
    /// </summary>
    /// <returns>true si había que registrarlo; false si todavía no venció, no venció pendiente o ya estaba registrado.</returns>
    public bool RecordExpiry(DateTime nowUtc)
    {
        if (!HasUnrecordedExpiry(nowUtc)) return false;
        ExpiryRecordedAtUtc = nowUtc;
        return true;
    }

    public override string ToString() => $"Invitation {{ Id = {Id}, Status = {Status} }}";

    private static bool HashEquals(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));

    private static void RequireUtc(DateTime instant)
    {
        if (instant.Kind != DateTimeKind.Utc) throw new ArgumentException("The instant must be UTC.", nameof(instant));
    }
}
