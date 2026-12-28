namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Centraliza los límites de texto que comparten las reglas de Domain, los validadores de Application y los mapeos de EF.</summary>
public static class TextLimits
{
    public const int PersonName = 100;
    public const int FirstName = PersonName;
    public const int LastName = PersonName;
    public const int PersonDisplayName = FirstName + 1 + LastName;
    public const int OrganizationName = 120;
    public const int ShortName = 60;
    public const int ProviderKeySuffix = 4;
    public const int Description = 500;
    public const int LongText = 4000;
    public const int AssistantMessage = 8000;
    public const int AssistantTitle = 80;
    /// <summary>El texto de una versión de términos o privacidad, en una cultura.</summary>
    public const int LegalDocument = 100_000;
    public const int AuditSearch = 100;
    public const int TaxIdType = 16;
    public const int TaxIdNumber = 32;
    public const int PhoneNumber = 100;
    /// <summary>Un correo o un teléfono enmascarados: tapar un correo de una sola letra le suma tres caracteres.</summary>
    public const int MaskedContact = ValueObjects.Email.MaxLength + 3;
    public const int WebAddress = 2048;
    public const int ShortCode = 20;
    public const int IpAddress = 45;
    /// <summary>El id de un aviso de la campana, estable y armado por su fuente (base de la 12).</summary>
    public const int NotificationId = 160;
    public const int IdempotencyKind = 80;
    public const int IdempotencyRoute = 300;
    public const int IdempotencyBodyHash = 64;
    public const int FileUse = 80;
    public const int StorageKey = 32;
    public const int ScheduledJobId = 128;
    public const int FileMediaType = 128;
    public const int FileSha256 = 64;
    public const int FileDownloadName = 160;
}
