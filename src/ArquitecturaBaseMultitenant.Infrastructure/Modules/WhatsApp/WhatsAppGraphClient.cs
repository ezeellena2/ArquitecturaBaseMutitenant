using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// La Graph API del alta embebida (v4) y del medio de pago. El cliente HTTP no registra URLs: el canje lleva el secreto de
/// la app y el código en la consulta. De Meta se conserva solo el código numérico del error.
/// </summary>
internal sealed class WhatsAppGraphClient(HttpClient client, IOptions<WhatsAppOptions> options) : IWhatsAppGraphClient
{
    /// <summary>El código de Meta para un parámetro inválido: en el canje, el código del alta venció o ya se usó.</summary>
    private const int InvalidParameter = 100;

    public async Task<Result<WhatsAppSignupResult>> CompleteSignupAsync(WhatsAppSignupInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.AppId) || string.IsNullOrWhiteSpace(settings.AppSecret))
            return WhatsAppErrors.NumberMetaRejected("configuration");
        var version = settings.GraphApiVersion;
        var exchange = await WhatsAppMetaGraphClient.SendAsync(client, version, HttpMethod.Get,
            "oauth/access_token?client_id=" + Uri.EscapeDataString(settings.AppId)
            + "&client_secret=" + Uri.EscapeDataString(settings.AppSecret) + "&code=" + Uri.EscapeDataString(input.Code),
            null, null, error => error.Code == InvalidParameter ? WhatsAppErrors.NumberSignupExpired : null, ct);
        if (exchange.IsFailure) return exchange.Error;
        using var exchanged = exchange.Value;
        if (WhatsAppMetaJson.Text(exchanged.RootElement, "access_token") is not { Length: > 0 } token)
            return WhatsAppErrors.NumberMetaRejected("token");
        var subscribed = await SubscriptionAsync(HttpMethod.Post, input.WabaId, token, ct);
        if (subscribed.IsFailure) return subscribed.Error;
        // En coexistencia el FINISH de Meta puede traer solo la cuenta: el número es el que la cuenta tiene registrado.
        var phoneNumberId = input.PhoneNumberId;
        if (phoneNumberId is null)
        {
            var numbers = await WhatsAppMetaGraphClient.SendAsync(client, version, HttpMethod.Get,
                Uri.EscapeDataString(input.WabaId) + "/phone_numbers?fields=id", token, null, null, ct);
            if (numbers.IsFailure) return numbers.Error;
            using var list = numbers.Value;
            phoneNumberId = WhatsAppMetaJson.TryArray(list.RootElement, "data", out var data) && data.GetArrayLength() > 0
                ? WhatsAppMetaJson.Text(data[0], "id") : null;
            if (phoneNumberId is not { Length: > 0 and <= TextLimits.ShortName })
                return WhatsAppErrors.NumberMetaRejected("phone_numbers");
        }
        string? pin = null;
        if (!input.Coexistence)
        {
            // Un número que se vuelve a conectar ya tiene su PIN en Meta (la verificación en dos pasos): otro da el error 133005.
            pin = input.Pin ?? string.Create(6, 0, static (digits, _) => { for (var index = 0; index < digits.Length; index++) digits[index] = (char)('0' + RandomNumberGenerator.GetInt32(10)); });
            var registered = await WhatsAppMetaGraphClient.SendAsync(client, version, HttpMethod.Post,
                Uri.EscapeDataString(phoneNumberId) + "/register", token, new { messaging_product = "whatsapp", pin }, null, ct);
            if (registered.IsFailure) return registered.Error;
            registered.Value.Dispose();
        }
        var phone = await WhatsAppMetaGraphClient.SendAsync(client, version, HttpMethod.Get,
            Uri.EscapeDataString(phoneNumberId) + "?fields=display_phone_number,verified_name", token, null, null, ct);
        if (phone.IsFailure) return phone.Error;
        using var phoneData = phone.Value;
        var display = WhatsAppMetaPhone.Create(WhatsAppMetaJson.Text(phoneData.RootElement, "display_phone_number"));
        if (display.IsFailure) return WhatsAppErrors.NumberMetaRejected("display_phone_number");
        var payment = await HasPaymentAsync(input.WabaId, token, ct);
        if (payment.IsFailure) return payment.Error;
        return new WhatsAppSignupResult(phoneNumberId, token, pin, display.Value,
            WhatsAppMetaJson.Text(phoneData.RootElement, "verified_name"), payment.Value);
    }

    public async Task<Result<bool>> HasPaymentAsync(string wabaId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        var account = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
            Uri.EscapeDataString(wabaId) + "?fields=primary_funding_id,timezone_id", token, null, null, ct);
        if (account.IsFailure) return account.Error;
        using var data = account.Value;
        return WhatsAppMetaJson.Text(data.RootElement, "primary_funding_id") is { Length: > 0 };
    }

    public Task<Result> SubscribeAsync(string wabaId, string token, CancellationToken ct) =>
        SubscriptionAsync(HttpMethod.Post, wabaId, token, ct);

    public Task<Result> UnsubscribeAsync(string wabaId, string token, CancellationToken ct) =>
        SubscriptionAsync(HttpMethod.Delete, wabaId, token, ct);

    /// <summary>La suscripción de la app a la cuenta (<c>{wabaId}/subscribed_apps</c>): POST la pone y DELETE la saca.</summary>
    private async Task<Result> SubscriptionAsync(HttpMethod method, string wabaId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var sent = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, method,
            Uri.EscapeDataString(wabaId) + "/subscribed_apps", token, null, null, ct);
        if (sent.IsFailure) return sent.Error;
        sent.Value.Dispose();
        return Result.Success();
    }
}
