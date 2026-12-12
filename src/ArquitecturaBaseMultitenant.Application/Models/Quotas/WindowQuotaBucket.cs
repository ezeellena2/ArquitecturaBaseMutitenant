namespace ArquitecturaBaseMultitenant.Application.Models.Quotas;

/// <summary>Identidad de un cubo en la organización activa. Se sella al reservar para devolver exactamente el mismo cupo.</summary>
public readonly record struct WindowQuotaKey(WindowQuotaPurpose Purpose, string WindowKey, string SubjectHash)
{
    public const int WindowKeyMaxLength = 32;
    public const int SubjectHashLength = 64;

    internal void Validate()
    {
        if (!Enum.IsDefined(Purpose))
            throw new ArgumentOutOfRangeException(nameof(Purpose));
        if (string.IsNullOrEmpty(WindowKey) || WindowKey.Length > WindowKeyMaxLength ||
            !WindowKey.All(character => char.IsAsciiLetterOrDigit(character) || character is ':' or '-'))
            throw new ArgumentException("The bucket needs a canonical window key.", nameof(WindowKey));
        if (SubjectHash is not { Length: SubjectHashLength } ||
            !SubjectHash.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new ArgumentException("The subject must be an opaque SHA-256 HMAC.", nameof(SubjectHash));
    }
}

/// <summary>Cubo de un sujeto y propósito en una ventana. Un tope de cero rechaza cualquier reserva.</summary>
public readonly record struct WindowQuotaBucket(WindowQuotaKey Key, DateTime ExpiresAtUtc, int Limit)
{
    internal void Validate()
    {
        if (ExpiresAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The expiry must be UTC.", nameof(ExpiresAtUtc));
        ArgumentOutOfRangeException.ThrowIfNegative(Limit);
    }
}
