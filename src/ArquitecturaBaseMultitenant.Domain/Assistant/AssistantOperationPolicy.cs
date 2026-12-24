using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Política de Plataforma para trabajo nuevo; no contiene credenciales.</summary>
public sealed record AssistantOperationPolicy
{
    public const int MaxTurnTimeoutSeconds = 900;
    public const int MaxProviderTimeoutSeconds = 300;
    public Guid? AuthoringModelId { get; init; }
    public Guid? ChannelModelId { get; init; }
    public Guid? DocumentModelId { get; init; }
    public string SpeechModel { get; init; } = "gpt-4o-mini-transcribe";
    public int TurnTimeoutSeconds { get; init; } = 180;
    public int ProviderTimeoutSeconds { get; init; } = 30;
    public int UploadConcurrencyLimit { get; init; } = 4;
    public int UploadQueueLimit { get; init; } = 8;
    public int UploadQueuePerOrganization { get; init; } = 2;
    public int UploadBodyTimeoutSeconds { get; init; } = 120;

    /// <summary>
    /// Una clave que puede viajar en el encabezado: visible, sin espacios ni caracteres pegados de más. Otra cosa rompe el pedido
    /// antes de salir.
    /// </summary>
    public static bool IsSpeechKey(string? key) => key is { Length: > 0 } && !key.AsSpan().ContainsAnyExceptInRange('!', '~');

    /// <summary>
    /// Los modelos de transcripción que informan su consumo en tokens, lo único que se sabe cobrar. Uno que se factura por
    /// duración se pagaría sin poder usar el texto.
    /// </summary>
    public static bool IsSpeechModelBilledByTokens(string? providerModelId) =>
        providerModelId is not null && (providerModelId.StartsWith("gpt-4o-transcribe", StringComparison.Ordinal)
            || providerModelId.StartsWith("gpt-4o-mini-transcribe", StringComparison.Ordinal));

    public bool IsValid() => AuthoringModelId != Guid.Empty && ChannelModelId != Guid.Empty && DocumentModelId != Guid.Empty
        && !string.IsNullOrWhiteSpace(SpeechModel) && SpeechModel.Length <= TextLimits.Description
        && TurnTimeoutSeconds is >= 30 and <= MaxTurnTimeoutSeconds && ProviderTimeoutSeconds is >= 5 and <= MaxProviderTimeoutSeconds
        && ProviderTimeoutSeconds <= TurnTimeoutSeconds && UploadConcurrencyLimit is >= 1 and <= 32
        && UploadQueueLimit is >= 0 and <= 128 && UploadQueuePerOrganization is >= 1 and <= 32
        && (UploadQueueLimit == 0 || UploadQueuePerOrganization <= UploadQueueLimit)
        && UploadBodyTimeoutSeconds is >= 15 and <= 300;
}
