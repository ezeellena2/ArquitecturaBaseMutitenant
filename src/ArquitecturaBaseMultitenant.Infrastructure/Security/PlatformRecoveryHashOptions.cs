using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Security;

/// <summary>
/// Claves HMAC para los códigos de recuperación de operadores (<c>Authentication:PlatformRecovery</c>): la activa
/// (<see cref="HashKey"/>) emite los nuevos y las anteriores (<see cref="PreviousKeys"/>) conservan los ya emitidos al
/// rotar. Cada clave exige al menos 32 bytes aleatorios en base64 y se valida al arrancar.
/// </summary>
internal sealed class PlatformRecoveryHashOptions : IValidatableObject
{
    public const string SectionName = "Authentication:PlatformRecovery";
    public const int MinKeyBytes = 32;

    [Required]
    public string HashKey { get; init; } = string.Empty;

    public string[] PreviousKeys { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!IsValidKey(HashKey))
        {
            yield return new ValidationResult(
                "HashKey must be at least 32 random bytes encoded in base64.", [nameof(HashKey)]);
        }

        if (PreviousKeys is null) yield break;
        for (var index = 0; index < PreviousKeys.Length; index++)
        {
            if (!IsValidKey(PreviousKeys[index]))
            {
                yield return new ValidationResult(
                    $"PreviousKeys[{index}] must be at least 32 random bytes encoded in base64.",
                    [$"{nameof(PreviousKeys)}[{index}]"]);
            }
        }
    }

    internal static bool IsValidKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value, buffer, out var length) && length >= MinKeyBytes;
    }
}
