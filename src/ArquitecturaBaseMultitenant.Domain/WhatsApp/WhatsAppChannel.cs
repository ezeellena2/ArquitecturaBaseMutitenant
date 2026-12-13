using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Un número conectado (decisión 2 de la E11): de una organización o de Plataforma (<see cref="OrganizationId"/> null).
/// Es global: el webhook y el outbox lo ubican por <see cref="PhoneNumberId"/> sin entrar a una organización.
/// Desconectado conserva la fila para que sus chats se lean (D7); el número se puede volver a conectar en otra fila.
/// </summary>
public sealed class WhatsAppChannel : Entity, IGlobalSecurityAudited, IVersioned
{
    private WhatsAppChannel() { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType =>
        OrganizationId is null ? SecurityEventType.PlatformSettingsChanged : SecurityEventType.TenantFeaturesChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => OrganizationId;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid? OrganizationId { get; private set; }
    /// <summary>La empresa que atiende el número; null atiende a toda la organización.</summary>
    public Guid? CompanyId { get; private set; }
    public string PhoneNumberId { get; private set; } = string.Empty;
    public string WabaId { get; private set; } = string.Empty;
    /// <summary>El número en E.164; el arranque desde la configuración puede no tenerlo.</summary>
    public string? DisplayNumber { get; private set; }
    public string? VerifiedName { get; private set; }
    public WhatsAppNumberStatus Status { get; private set; }
    public WhatsAppQualityRating QualityRating { get; private set; }
    public bool QualityFlagged { get; private set; }
    /// <summary>
    /// La hora de la entrada del último <c>phone_number_quality_update</c> que trajo calificación; ordena solo la calificación
    /// (KAN-676). Meta manda la calificación y la bandera por separado: cada una lleva su hora.
    /// </summary>
    public DateTime? QualityRatingEventAtUtc { get; private set; }
    /// <summary>La hora de la entrada del último aviso que trajo la bandera; ordena solo la bandera (KAN-676).</summary>
    public DateTime? QualityFlagEventAtUtc { get; private set; }
    public DateTime? RestrictedUntilUtc { get; private set; }
    public bool IsPermanentlyRestricted { get; private set; }
    /// <summary>
    /// La hora de Meta (<c>entry.time</c>) del último <c>account_update</c> aplicado: uno anterior llegó tarde y no cambia nada.
    /// Null: ninguno con hora todavía, también en la fila que escribió la versión anterior.
    /// </summary>
    public DateTime? AccountEventAtUtc { get; private set; }
    public bool Coexistence { get; private set; }
    public WhatsAppChannelSource Source { get; private set; }
    /// <summary>Plataforma: si el número también atiende consultas (además de códigos y avisos).</summary>
    public bool ConsultationsEnabled { get; private set; }
    /// <summary>Zona del corte mensual del cupo gratis.</summary>
    public string UsageTimeZoneId { get; private set; } = string.Empty;
    [NotAudited] public byte[] EncryptedToken { get; private set; } = [];
    [NotAudited] public byte[]? EncryptedPin { get; private set; }
    public DateTime ConnectedAtUtc { get; private set; }
    public DateTime? DisconnectedAtUtc { get; private set; }
    public bool IsDisconnected => Status == WhatsAppNumberStatus.Disconnected;

    public static WhatsAppNumberStatus ResolveStatus(
        WhatsAppNumberStatus storedStatus,
        DateTime? restrictedUntilUtc,
        bool isPermanentlyRestricted,
        DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (storedStatus == WhatsAppNumberStatus.Disconnected) return WhatsAppNumberStatus.Disconnected;
        if (storedStatus == WhatsAppNumberStatus.ReconnectRequired) return WhatsAppNumberStatus.ReconnectRequired;
        var activeRestriction = isPermanentlyRestricted || (restrictedUntilUtc is { } until && until > nowUtc);
        if (activeRestriction) return WhatsAppNumberStatus.Restricted;
        return storedStatus == WhatsAppNumberStatus.Restricted ? WhatsAppNumberStatus.Connected : storedStatus;
    }

    public bool IsRestricted(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return !IsDisconnected && (IsPermanentlyRestricted || (RestrictedUntilUtc is { } until && until > nowUtc));
    }

    public WhatsAppNumberStatus EffectiveStatus(DateTime nowUtc) =>
        ResolveStatus(Status, RestrictedUntilUtc, IsPermanentlyRestricted, nowUtc);

    public static WhatsAppChannel Connect(Guid? organizationId, Guid? companyId, string phoneNumberId, string wabaId,
        PhoneNumber? displayNumber, string? verifiedName, bool coexistence, bool hasPayment, WhatsAppChannelSource source,
        string usageTimeZoneId, DateTime nowUtc, WhatsAppQualityRating qualityRating = WhatsAppQualityRating.Unknown)
    {
        if (organizationId == Guid.Empty || companyId == Guid.Empty) throw new ArgumentException("Empty identifiers are invalid.");
        if (organizationId is null && companyId is not null) throw new ArgumentException("Platform numbers serve no company.", nameof(companyId));
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        if (source == WhatsAppChannelSource.Signup && (string.IsNullOrWhiteSpace(wabaId) || displayNumber is null))
            throw new ArgumentException("The signup requires the Meta account and the number.");
        ArgumentNullException.ThrowIfNull(wabaId);
        if (organizationId is not null && source != WhatsAppChannelSource.Signup) throw new ArgumentException("Organizations connect with the signup.", nameof(source));
        ArgumentException.ThrowIfNullOrWhiteSpace(usageTimeZoneId);
        if (phoneNumberId.Length > TextLimits.ShortName || wabaId.Length > TextLimits.ShortName)
            throw new ArgumentException("Meta identifiers are too long.");
        if (verifiedName?.Length > TextLimits.OrganizationName) throw new ArgumentException("The verified name is too long.", nameof(verifiedName));
        if (!Enum.IsDefined(qualityRating)) throw new ArgumentOutOfRangeException(nameof(qualityRating));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return new WhatsAppChannel
        {
            OrganizationId = organizationId,
            CompanyId = companyId,
            PhoneNumberId = phoneNumberId,
            WabaId = wabaId,
            DisplayNumber = displayNumber?.Value,
            VerifiedName = string.IsNullOrWhiteSpace(verifiedName) ? null : verifiedName.Trim(),
            QualityRating = qualityRating,
            Coexistence = coexistence,
            Source = source,
            UsageTimeZoneId = usageTimeZoneId,
            ConnectedAtUtc = nowUtc,
            Status = hasPayment ? WhatsAppNumberStatus.Connected : WhatsAppNumberStatus.PaymentMissing,
            // El de Plataforma conectado por la pantalla atiende consultas; el que sale de la configuración (una instalación de la
            // Etapa 8) sigue solo con el bot de ingreso hasta que un operador las prende.
            ConsultationsEnabled = organizationId is null && source == WhatsAppChannelSource.Signup,
        };
    }

    public void ProtectSecrets(byte[] encryptedToken, byte[]? encryptedPin)
    {
        if (encryptedToken is not { Length: > 0 }) throw new ArgumentException("An encrypted token is required.", nameof(encryptedToken));
        EncryptedToken = encryptedToken;
        EncryptedPin = encryptedPin;
    }

    /// <summary>
    /// Vuelve a conectar sobre el mismo canal vigente: actualiza credenciales y metadatos de Meta conservando <c>ChannelId</c>,
    /// el bot, los chats y el contador del mes.
    /// </summary>
    public void Reconnect(Guid? companyId, string wabaId, PhoneNumber displayNumber, string? verifiedName,
        bool coexistence, bool hasPayment, DateTime? nowUtc = null,
        WhatsAppQualityRating qualityRating = WhatsAppQualityRating.Unknown)
    {
        if (IsDisconnected) throw new InvalidOperationException("A disconnected number cannot be reconnected in place.");
        if (companyId == Guid.Empty) throw new ArgumentException("Empty identifiers are invalid.", nameof(companyId));
        if (OrganizationId is null && companyId is not null) throw new ArgumentException("Platform numbers serve no company.", nameof(companyId));
        if (string.IsNullOrWhiteSpace(wabaId) || displayNumber is null)
            throw new ArgumentException("The signup requires the Meta account and the number.");
        if (wabaId.Length > TextLimits.ShortName) throw new ArgumentException("Meta identifiers are too long.", nameof(wabaId));
        if (verifiedName?.Length > TextLimits.OrganizationName) throw new ArgumentException("The verified name is too long.", nameof(verifiedName));
        if (nowUtc is { Kind: not DateTimeKind.Utc }) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (!Enum.IsDefined(qualityRating)) throw new ArgumentOutOfRangeException(nameof(qualityRating));
        if (OrganizationId is null && Source == WhatsAppChannelSource.Configuration)
            ConsultationsEnabled = true;
        CompanyId = companyId;
        WabaId = wabaId;
        DisplayNumber = displayNumber.Value;
        VerifiedName = string.IsNullOrWhiteSpace(verifiedName) ? null : verifiedName.Trim();
        if (qualityRating != WhatsAppQualityRating.Unknown) QualityRating = qualityRating;
        Coexistence = coexistence;
        Source = WhatsAppChannelSource.Signup;
        var restricted = nowUtc is { } now ? IsRestricted(now) : (IsPermanentlyRestricted || RestrictedUntilUtc is not null);
        Status = restricted
            ? WhatsAppNumberStatus.Restricted
            : hasPayment ? WhatsAppNumberStatus.Connected : WhatsAppNumberStatus.PaymentMissing;
    }

    /// <summary>El arranque vuelve a leer la configuración: un número que salió de ahí la sigue mientras nadie lo conecte por el alta.</summary>
    public bool RefreshFromConfiguration(string wabaId, PhoneNumber? displayNumber)
    {
        ArgumentNullException.ThrowIfNull(wabaId);
        if (Source != WhatsAppChannelSource.Configuration || IsDisconnected) throw new InvalidOperationException("Only configured numbers follow the configuration.");
        if (wabaId.Length > TextLimits.ShortName) throw new ArgumentException("Meta identifiers are too long.", nameof(wabaId));
        if (WabaId == wabaId && DisplayNumber == displayNumber?.Value) return false;
        WabaId = wabaId;
        DisplayNumber = displayNumber?.Value;
        return true;
    }

    /// <summary>Lo que dijo Meta sobre el medio de pago; un número desconectado o pendiente de reconexión/restringido no cambia.</summary>
    public bool ApplyPayment(bool hasPayment, DateTime? nowUtc = null)
    {
        if (nowUtc is { Kind: not DateTimeKind.Utc }) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (IsDisconnected || Status == WhatsAppNumberStatus.ReconnectRequired) return false;
        var restricted = nowUtc is { } now ? IsRestricted(now) : (IsPermanentlyRestricted || RestrictedUntilUtc is not null);
        if (restricted) return false;
        var next = hasPayment ? WhatsAppNumberStatus.Connected : WhatsAppNumberStatus.PaymentMissing;
        if (Status == next) return false;
        Status = next;
        return true;
    }

    public bool ApplyCheck(bool hasPayment, WhatsAppQualityRating qualityRating, DateTime nowUtc)
    {
        if (!Enum.IsDefined(qualityRating)) throw new ArgumentOutOfRangeException(nameof(qualityRating));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (IsDisconnected) return false;
        var next = IsRestricted(nowUtc)
            ? WhatsAppNumberStatus.Restricted
            : hasPayment ? WhatsAppNumberStatus.Connected : WhatsAppNumberStatus.PaymentMissing;
        var changed = Status != next;
        Status = next;
        if (qualityRating != WhatsAppQualityRating.Unknown && QualityRating != qualityRating)
        {
            QualityRating = qualityRating;
            changed = true;
        }
        return changed;
    }

    public bool MarkReconnectRequired()
    {
        if (IsDisconnected || Status == WhatsAppNumberStatus.ReconnectRequired) return false;
        Status = WhatsAppNumberStatus.ReconnectRequired;
        return true;
    }

    public bool ApplyRestriction(bool permanent, DateTime? untilUtc, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (untilUtc is { Kind: not DateTimeKind.Utc }) throw new ArgumentException("UTC required.", nameof(untilUtc));
        if (IsDisconnected) return false;
        if (!permanent && untilUtc is not null && untilUtc <= nowUtc)
            return ClearRestriction();

        var effectivePermanent = permanent || untilUtc is null;
        DateTime? effectiveUntil = effectivePermanent ? null : untilUtc;
        var changed = IsPermanentlyRestricted != effectivePermanent || RestrictedUntilUtc != effectiveUntil;
        IsPermanentlyRestricted = effectivePermanent;
        RestrictedUntilUtc = effectiveUntil;
        if (Status != WhatsAppNumberStatus.ReconnectRequired && Status != WhatsAppNumberStatus.Restricted)
        {
            Status = WhatsAppNumberStatus.Restricted;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Lo que dijo Meta de la cuenta por <c>account_update</c> (KAN-52), con la hora de su entrada: Meta no garantiza el orden, así
    /// que un evento anterior al último aplicado se descarta. Sin hora no se puede ordenar y se aplica. Devuelve si cambió algo,
    /// también si solo avanzó la hora: así una reactivación que no cambió nada frena igual una restricción vieja que llega después.
    /// </summary>
    public bool ApplyAccountEvent(bool restricted, bool permanent, DateTime? untilUtc, DateTime? occurredAtUtc, DateTime nowUtc)
    {
        if (occurredAtUtc is { Kind: not DateTimeKind.Utc }) throw new ArgumentException("UTC required.", nameof(occurredAtUtc));
        if (IsDisconnected || (occurredAtUtc is { } at && AccountEventAtUtc is { } last && at < last)) return false;
        var changed = restricted ? ApplyRestriction(permanent, untilUtc, nowUtc) : ClearRestriction();
        if (occurredAtUtc is { } time && AccountEventAtUtc != time)
        {
            AccountEventAtUtc = time;
            changed = true;
        }
        return changed;
    }

    public bool ClearRestriction()
    {
        var changed = IsPermanentlyRestricted || RestrictedUntilUtc is not null;
        IsPermanentlyRestricted = false;
        RestrictedUntilUtc = null;
        if (!IsDisconnected && Status == WhatsAppNumberStatus.Restricted)
        {
            Status = WhatsAppNumberStatus.Connected;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Aplica la calidad que informó Meta. La calificación y la bandera se ordenan cada una por su hora: un campo con
    /// <paramref name="occurredAtUtc"/> anterior al último aviso que trajo ese mismo campo no cambia nada, porque Meta no
    /// garantiza el orden y uno viejo no pisa al nuevo (KAN-676); un campo que no vino no mueve su hora. Devuelve si cambió
    /// la calificación o la bandera; las horas pueden avanzar sin que cambie ninguna.
    /// </summary>
    public bool ApplyQuality(WhatsAppQualityRating? qualityRating, bool? flagged, DateTime? occurredAtUtc = null)
    {
        if (qualityRating is { } rating && !Enum.IsDefined(rating))
            throw new ArgumentOutOfRangeException(nameof(qualityRating));
        if (IsDisconnected) return false;
        var changed = false;
        if (qualityRating is { } next && next != WhatsAppQualityRating.Unknown && !IsOlder(occurredAtUtc, QualityRatingEventAtUtc))
        {
            QualityRatingEventAtUtc = occurredAtUtc ?? QualityRatingEventAtUtc;
            changed |= QualityRating != next;
            QualityRating = next;
        }
        if (flagged is { } flag && !IsOlder(occurredAtUtc, QualityFlagEventAtUtc))
        {
            QualityFlagEventAtUtc = occurredAtUtc ?? QualityFlagEventAtUtc;
            changed |= QualityFlagged != flag;
            QualityFlagged = flag;
        }
        return changed;
    }

    private static bool IsOlder(DateTime? occurredAtUtc, DateTime? appliedAtUtc) =>
        occurredAtUtc is { } at && appliedAtUtc is { } last && at < last;

    public void ServeCompany(Guid? companyId)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("Empty company id.", nameof(companyId));
        if (OrganizationId is null && companyId is not null) throw new InvalidOperationException("Platform numbers serve no company.");
        CompanyId = companyId;
    }

    public void SetConsultations(bool enabled)
    {
        if (OrganizationId is not null) throw new InvalidOperationException("Only the platform number has consultations.");
        ConsultationsEnabled = enabled;
    }

    /// <summary>D7: deja los chats para leer, descarta el token y conserva el PIN cifrado para reconectar el mismo número.</summary>
    public void Disconnect(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (IsDisconnected) return;
        Status = WhatsAppNumberStatus.Disconnected;
        DisconnectedAtUtc = nowUtc;
        EncryptedToken = [];
    }

    /// <summary>Plataforma no tiene zona propia: su cupo se corta en UTC.</summary>
    public static string PlatformUsageTimeZoneId => TimeZoneInfo.Utc.Id;

    /// <summary>El primer día del mes del cupo, con la fecha local del número.</summary>
    public static DateOnly UsageMonth(DateTime local) => new(local.Year, local.Month, 1);
}
