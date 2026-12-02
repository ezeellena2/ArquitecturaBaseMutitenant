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
    /// Canjea el código del alta (vive 30 segundos), suscribe la app, registra el número salvo en coexistencia y lee sus datos.
    /// En coexistencia el alta puede traer solo la cuenta: el número se resuelve desde ella. Registra con
    /// <see cref="WhatsAppSignupInput.Pin"/> si viene (el que ya tiene un número que se vuelve a conectar) y, si no, con uno nuevo.
    /// </summary>
    Task<Result<WhatsAppSignupResult>> CompleteSignupAsync(WhatsAppSignupInput input, CancellationToken ct);

    /// <summary>
    /// Paso 1 del alta embebida (KAN-109, KAN-42): canjea el código, valida reconexión esperada si corresponde y en coexistencia
    /// con varios números devuelve candidatos firmados sin suscribir ni registrar todavía.
    /// </summary>
    async Task<Result<WhatsAppSignupStartOutcome>> StartSignupAsync(WhatsAppSignupInput input,
        Func<IReadOnlyCollection<string>, CancellationToken, Task<IReadOnlySet<string>>> findConnectedPhoneIds, CancellationToken ct)
    {
        var completed = await CompleteSignupAsync(input, ct);
        return completed.IsSuccess
            ? Result.Success(new WhatsAppSignupStartOutcome(completed.Value, null))
            : Result.Failure<WhatsAppSignupStartOutcome>(completed.Error);
    }

    /// <summary>Paso 2 del alta embebida tras elegir un número de la lista devuelta por <see cref="StartSignupAsync"/>.</summary>
    Task<Result<WhatsAppSignupResult>> FinishSelectionAsync(WhatsAppSignupSelectionInput input, CancellationToken ct) =>
        Task.FromResult(Result.Failure<WhatsAppSignupResult>(WhatsAppErrors.NumberSelectionInvalid));

    /// <summary>Si la cuenta de Meta tiene medio de pago (<c>primary_funding_id</c>).</summary>
    Task<Result<bool>> HasPaymentAsync(string wabaId, string token, CancellationToken ct);

    /// <summary>Consulta estado de pago y calidad del número en Meta (KAN-42, KAN-52).</summary>
    async Task<Result<WhatsAppChannelCheckResult>> CheckChannelAsync(string wabaId, string phoneNumberId, string token, CancellationToken ct)
    {
        var payment = await HasPaymentAsync(wabaId, token, ct);
        return payment.IsSuccess
            ? Result.Success(new WhatsAppChannelCheckResult(payment.Value, WhatsAppQualityRating.Unknown))
            : Result.Failure<WhatsAppChannelCheckResult>(payment.Error);
    }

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

public sealed record WhatsAppSignupSelectionInput(string SelectionToken, string SelectedPhoneNumberId, bool IsPlatform,
    Guid UserId, Guid? OrganizationId, Guid? ExpectedChannelId, string? ExpectedPhoneNumberId, string? ExpectedDisplayNumber)
{
    public override string ToString() => nameof(WhatsAppSignupSelectionInput);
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
