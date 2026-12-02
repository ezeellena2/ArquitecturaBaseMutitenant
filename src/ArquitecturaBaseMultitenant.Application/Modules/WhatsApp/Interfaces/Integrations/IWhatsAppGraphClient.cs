using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>
/// La Graph API de Meta para administrar números. Se llama fuera de la transacción del caso de uso; los errores salen como
/// <c>WhatsApp.Number.SignupExpired</c>, <c>WhatsApp.Number.TwoStepVerification</c> o <c>WhatsApp.Number.MetaRejected</c>.
/// </summary>
public interface IWhatsAppGraphClient
{
    /// <summary>
    /// Paso 1 del alta embebida (KAN-109, KAN-42): canjea el código (vive 30 segundos) y valida la reconexión esperada si
    /// corresponde. Con un número, suscribe la app, lo registra salvo en coexistencia (con <see cref="WhatsAppSignupInput.Pin"/>
    /// si viene, el que ya tiene un número que se vuelve a conectar, y si no con uno nuevo) y lee sus datos. En coexistencia sin
    /// número, la cuenta con varios devuelve candidatos firmados sin suscribir ni registrar todavía.
    /// </summary>
    Task<Result<WhatsAppSignupStartOutcome>> StartSignupAsync(WhatsAppSignupInput input,
        Func<IReadOnlyCollection<string>, CancellationToken, Task<IReadOnlySet<string>>> findConnectedPhoneIds, CancellationToken ct);

    /// <summary>
    /// Paso 2 del alta embebida tras elegir un número de la lista devuelta por <see cref="StartSignupAsync"/>. El número que se
    /// reconecta es el que quedó sellado en el paso 1: uno distinto en el pedido invalida la selección.
    /// </summary>
    Task<Result<WhatsAppSignupSelection>> FinishSelectionAsync(WhatsAppSignupSelectionInput input, CancellationToken ct);

    /// <summary>Si la cuenta de Meta tiene medio de pago (<c>primary_funding_id</c>).</summary>
    Task<Result<bool>> HasPaymentAsync(string wabaId, string token, CancellationToken ct);

    /// <summary>Consulta estado de pago y calidad del número en Meta (KAN-42, KAN-52).</summary>
    Task<Result<WhatsAppChannelCheckResult>> CheckChannelAsync(string wabaId, string phoneNumberId, string token, CancellationToken ct);

    /// <summary>Vuelve a suscribir la app a la cuenta de Meta (<c>POST {wabaId}/subscribed_apps</c>, que se puede repetir).</summary>
    Task<Result> SubscribeAsync(string wabaId, string token, CancellationToken ct);

    /// <summary>Desuscribe la app de la cuenta de Meta (<c>DELETE {wabaId}/subscribed_apps</c>) cuando ya no tiene números vigentes.</summary>
    Task<Result> UnsubscribeAsync(string wabaId, string token, CancellationToken ct);
}

/// <summary>
/// Lo que trae el alta embebida. <c>Pin</c> es el PIN de la verificación en dos pasos que ya tiene un número vigente
/// que se vuelve a conectar: Meta pide el mismo (error 133005) y el alta lo usa en lugar de crear otro.
/// </summary>
public sealed record WhatsAppSignupInput(string Code, string? PhoneNumberId, string WabaId, bool Coexistence, string? Pin = null,
    bool IsPlatform = false, Guid? UserId = null, Guid? OrganizationId = null, Guid? ExpectedChannelId = null,
    string? ExpectedPhoneNumberId = null, string? ExpectedDisplayNumber = null)
{
    public override string ToString() => nameof(WhatsAppSignupInput);
}

/// <summary>El paso 2: el token sellado del paso 1, el número elegido, quién lo pide y, si lo manda, el número que se reconecta.</summary>
public sealed record WhatsAppSignupSelectionInput(string SelectionToken, string SelectedPhoneNumberId, bool IsPlatform,
    Guid UserId, Guid? OrganizationId, Guid? ExpectedChannelId)
{
    public override string ToString() => nameof(WhatsAppSignupSelectionInput);
}

/// <summary>El número que conectó el paso 2 y el que se reconecta según el token sellado del paso 1 (null si es un alta).</summary>
public sealed record WhatsAppSignupSelection(WhatsAppSignupResult Connected, Guid? ExpectedChannelId)
{
    public override string ToString() => nameof(WhatsAppSignupSelection);
}

public sealed record WhatsAppSignupStartOutcome(WhatsAppSignupResult? Connected, WhatsAppNumberSelectionResponse? Selection)
{
    public override string ToString() => nameof(WhatsAppSignupStartOutcome);
}

public sealed record WhatsAppChannelCheckResult(bool HasPayment, WhatsAppQualityRating QualityRating);

/// <summary>El token del número, el PIN de registro (null en coexistencia) y lo que Meta dice del número.</summary>
public sealed record WhatsAppSignupResult(string PhoneNumberId, string Token, string? Pin, PhoneNumber DisplayNumber, string? VerifiedName, bool HasPayment,
    WhatsAppQualityRating QualityRating = WhatsAppQualityRating.Unknown, string? WabaId = null)
{
    public override string ToString() => nameof(WhatsAppSignupResult);
}
