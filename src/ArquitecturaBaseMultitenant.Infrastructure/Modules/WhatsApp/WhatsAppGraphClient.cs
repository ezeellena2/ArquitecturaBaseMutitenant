using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// La Graph API del alta embebida (v4), verificación de pago/calidad y selección multi-número (KAN-109, KAN-42, KAN-52).
/// El cliente HTTP no registra URLs: el canje lleva el secreto de la app y el código en la consulta.
/// </summary>
internal sealed class WhatsAppGraphClient(HttpClient client, IOptions<WhatsAppOptions> options,
    IDataProtectionProvider? dataProtection = null, TimeProvider? clock = null) : IWhatsAppGraphClient
{
    private const int InvalidParameter = 100;
    private const string TwoStepVerificationCode = "133005";
    private const int MaxSelectionCandidates = 100;
    private const string SelectionPurpose = "WhatsAppSignupSelection";
    private static readonly TimeSpan SelectionLifetime = TimeSpan.FromMinutes(10);

    public async Task<Result<WhatsAppSignupResult>> CompleteSignupAsync(WhatsAppSignupInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var exchange = await ExchangeCodeAsync(input.Code, ct);
        if (exchange.IsFailure) return exchange.Error;
        var token = exchange.Value;
        var subscribed = await SubscriptionAsync(HttpMethod.Post, input.WabaId, token, ct);
        if (subscribed.IsFailure) return subscribed.Error;
        var phoneNumberId = input.PhoneNumberId;
        if (phoneNumberId is null)
        {
            var numbers = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
                Uri.EscapeDataString(input.WabaId) + "/phone_numbers?fields=id", token, null, null, ct);
            if (numbers.IsFailure) return numbers.Error;
            using var list = numbers.Value;
            phoneNumberId = WhatsAppMetaJson.TryArray(list.RootElement, "data", out var data) && data.GetArrayLength() > 0
                ? WhatsAppMetaJson.Text(data[0], "id") : null;
            if (phoneNumberId is not { Length: > 0 and <= TextLimits.ShortName })
                return WhatsAppErrors.NumberMetaRejected("phone_numbers");
        }
        return await CompleteResolvedSignupAsync(input.WabaId, phoneNumberId, token, input.Coexistence, input.Pin, ct);
    }

    public async Task<Result<WhatsAppSignupStartOutcome>> StartSignupAsync(WhatsAppSignupInput input,
        Func<IReadOnlyCollection<string>, CancellationToken, Task<IReadOnlySet<string>>> findConnectedPhoneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(findConnectedPhoneIds);
        var exchange = await ExchangeCodeAsync(input.Code, ct);
        if (exchange.IsFailure) return exchange.Error;
        var token = exchange.Value;

        if (input.PhoneNumberId is { } explicitPhoneId)
        {
            if (input.ExpectedPhoneNumberId is { } expectedId && !string.Equals(explicitPhoneId, expectedId, StringComparison.Ordinal))
            {
                var mismatch = await ResolveDisplayForMismatchAsync(explicitPhoneId, null, token, ct);
                return WhatsAppErrors.NumberReconnectMismatch(mismatch, input.ExpectedDisplayNumber ?? expectedId);
            }
            var completed = await FinalizeWithSubscribeAsync(input.WabaId, explicitPhoneId, token, input.Coexistence, input.Pin, ct);
            return completed.IsSuccess ? new WhatsAppSignupStartOutcome(completed.Value, null) : completed.Error;
        }

        var listResult = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
            Uri.EscapeDataString(input.WabaId) + $"/phone_numbers?fields=id,display_phone_number,verified_name,quality_rating&limit={MaxSelectionCandidates}",
            token, null, null, ct);
        if (listResult.IsFailure) return listResult.Error;
        var candidates = new List<CandidateRow>();
        using (var doc = listResult.Value)
        {
            if (WhatsAppMetaJson.TryArray(doc.RootElement, "data", out var items))
                foreach (var item in items.EnumerateArray())
                {
                    if (candidates.Count >= MaxSelectionCandidates) break;
                    if (WhatsAppMetaJson.Text(item, "id") is not { Length: > 0 and <= TextLimits.ShortName } id) continue;
                    var rawDisplay = WhatsAppMetaJson.Text(item, "display_phone_number");
                    var normalizedDisplay = WhatsAppMetaPhone.Create(rawDisplay) is { IsSuccess: true, Value: var phone }
                        ? phone.Value : rawDisplay ?? id;
                    candidates.Add(new CandidateRow(id, normalizedDisplay, WhatsAppMetaJson.Text(item, "verified_name"),
                        ParseQualityRating(WhatsAppMetaJson.Text(item, "quality_rating"))));
                }
        }
        if (candidates.Count == 0)
            return WhatsAppErrors.NumberMetaRejected("phone_numbers");

        if (candidates.Count == 1)
        {
            var single = candidates[0];
            if (input.ExpectedPhoneNumberId is { } expectedId && !string.Equals(single.PhoneNumberId, expectedId, StringComparison.Ordinal))
                return WhatsAppErrors.NumberReconnectMismatch(single.DisplayNumber, input.ExpectedDisplayNumber ?? expectedId);
            var completed = await FinalizeWithSubscribeAsync(input.WabaId, single.PhoneNumberId, token, input.Coexistence, input.Pin, ct);
            return completed.IsSuccess ? new WhatsAppSignupStartOutcome(completed.Value, null) : completed.Error;
        }

        if (dataProtection is null || clock is null)
            throw new InvalidOperationException("Data protection and clock are required for multi-number selection.");
        var wabaMeta = await FetchWabaMetadataAsync(input.WabaId, token, ct);
        if (wabaMeta.IsFailure) return wabaMeta.Error;
        var connected = await findConnectedPhoneIds([.. candidates.Select(candidate => candidate.PhoneNumberId)], ct);
        var responseCandidates = candidates.Select(candidate => new WhatsAppNumberSelectionCandidate(
            candidate.PhoneNumberId, candidate.DisplayNumber, candidate.VerifiedName,
            connected.Contains(candidate.PhoneNumberId), candidate.QualityRating)).ToArray();
        var payload = new SelectionPayload(input.WabaId, wabaMeta.Value.Name, token,
            [.. candidates.Select(candidate => candidate.PhoneNumberId)],
            candidates.ToDictionary(candidate => candidate.PhoneNumberId, candidate => candidate.DisplayNumber, StringComparer.Ordinal),
            input.UserId ?? Guid.Empty, input.OrganizationId, input.IsPlatform,
            input.ExpectedChannelId, input.ExpectedPhoneNumberId, input.ExpectedDisplayNumber,
            clock.GetUtcNow().UtcDateTime.Add(SelectionLifetime));
        var protectedToken = dataProtection.CreateProtector(SelectionPurpose).Protect(JsonSerializer.Serialize(payload));
        return new WhatsAppSignupStartOutcome(null,
            new WhatsAppNumberSelectionResponse(protectedToken, input.WabaId, wabaMeta.Value.Name, responseCandidates));
    }

    public async Task<Result<WhatsAppSignupResult>> FinishSelectionAsync(WhatsAppSignupSelectionInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (dataProtection is null || clock is null)
            return WhatsAppErrors.NumberSelectionInvalid;

        SelectionPayload? payload;
        try
        {
            var raw = dataProtection.CreateProtector(SelectionPurpose).Unprotect(input.SelectionToken);
            payload = JsonSerializer.Deserialize<SelectionPayload>(raw);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return WhatsAppErrors.NumberSelectionInvalid;
        }
        if (payload is null
            || payload.UserId != input.UserId
            || payload.IsPlatform != input.IsPlatform
            || payload.OrganizationId != input.OrganizationId
            || (payload.ExpectedChannelId is { } pExpected && input.ExpectedChannelId is { } iExpected && pExpected != iExpected)
            || !payload.AllowedPhoneIds.Contains(input.SelectedPhoneNumberId, StringComparer.Ordinal))
            return WhatsAppErrors.NumberSelectionInvalid;
        if (payload.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
            return WhatsAppErrors.NumberSelectionExpired;

        var expectedPhoneId = payload.ExpectedPhoneNumberId ?? input.ExpectedPhoneNumberId;
        var expectedDisplay = payload.ExpectedDisplayNumber ?? input.ExpectedDisplayNumber;
        if (expectedPhoneId is not null && !string.Equals(input.SelectedPhoneNumberId, expectedPhoneId, StringComparison.Ordinal))
        {
            var chosenDisplay = payload.DisplayNumbers.GetValueOrDefault(input.SelectedPhoneNumberId) ?? input.SelectedPhoneNumberId;
            return WhatsAppErrors.NumberReconnectMismatch(chosenDisplay, expectedDisplay ?? expectedPhoneId);
        }

        return await FinalizeWithSubscribeAsync(payload.WabaId, input.SelectedPhoneNumberId, payload.AccessToken,
            coexistence: true, inputPin: null, ct);
    }

    public async Task<Result<bool>> HasPaymentAsync(string wabaId, string token, CancellationToken ct)
    {
        var meta = await FetchWabaMetadataAsync(wabaId, token, ct);
        return meta.IsSuccess ? meta.Value.HasPayment : meta.Error;
    }

    public async Task<Result<WhatsAppChannelCheckResult>> CheckChannelAsync(string wabaId, string phoneNumberId, string token, CancellationToken ct)
    {
        var payment = await HasPaymentAsync(wabaId, token, ct);
        if (payment.IsFailure) return payment.Error;
        var phone = await FetchPhoneAsync(phoneNumberId, token, ct);
        if (phone.IsFailure) return phone.Error;
        return new WhatsAppChannelCheckResult(payment.Value, phone.Value.QualityRating);
    }

    public Task<Result> SubscribeAsync(string wabaId, string token, CancellationToken ct) =>
        SubscriptionAsync(HttpMethod.Post, wabaId, token, ct);

    public Task<Result> UnsubscribeAsync(string wabaId, string token, CancellationToken ct) =>
        SubscriptionAsync(HttpMethod.Delete, wabaId, token, ct);

    internal static WhatsAppQualityRating ParseQualityRating(string? value) =>
        value?.Trim().ToUpperInvariant() switch
        {
            "GREEN" => WhatsAppQualityRating.Green,
            "YELLOW" => WhatsAppQualityRating.Yellow,
            "RED" => WhatsAppQualityRating.Red,
            _ => WhatsAppQualityRating.Unknown,
        };

    private async Task<Result<string>> ExchangeCodeAsync(string code, CancellationToken ct)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.AppId) || string.IsNullOrWhiteSpace(settings.AppSecret))
            return WhatsAppErrors.NumberMetaRejected("configuration");
        var exchange = await WhatsAppMetaGraphClient.SendAsync(client, settings.GraphApiVersion, HttpMethod.Get,
            "oauth/access_token?client_id=" + Uri.EscapeDataString(settings.AppId)
            + "&client_secret=" + Uri.EscapeDataString(settings.AppSecret) + "&code=" + Uri.EscapeDataString(code),
            null, null, error => error.Code == InvalidParameter ? WhatsAppErrors.NumberSignupExpired : null, ct);
        if (exchange.IsFailure) return exchange.Error;
        using var exchanged = exchange.Value;
        return WhatsAppMetaJson.Text(exchanged.RootElement, "access_token") is { Length: > 0 } token
            ? token
            : WhatsAppErrors.NumberMetaRejected("token");
    }

    private async Task<Result<WhatsAppSignupResult>> FinalizeWithSubscribeAsync(string wabaId, string phoneNumberId, string token,
        bool coexistence, string? inputPin, CancellationToken ct)
    {
        var subscribed = await SubscriptionAsync(HttpMethod.Post, wabaId, token, ct);
        if (subscribed.IsFailure) return subscribed.Error;
        return await CompleteResolvedSignupAsync(wabaId, phoneNumberId, token, coexistence, inputPin, ct);
    }

    private async Task<Result<WhatsAppSignupResult>> CompleteResolvedSignupAsync(string wabaId, string phoneNumberId, string token,
        bool coexistence, string? inputPin, CancellationToken ct)
    {
        string? pin = null;
        if (!coexistence)
        {
            pin = inputPin ?? string.Create(6, 0, static (digits, _) => { for (var index = 0; index < digits.Length; index++) digits[index] = (char)('0' + RandomNumberGenerator.GetInt32(10)); });
            var registered = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Post,
                Uri.EscapeDataString(phoneNumberId) + "/register", token, new { messaging_product = "whatsapp", pin }, null, ct);
            if (registered.IsFailure)
            {
                if (IsMetaCode(registered.Error, TwoStepVerificationCode))
                {
                    var display = await ResolveDisplayForMismatchAsync(phoneNumberId, null, token, ct);
                    return WhatsAppErrors.NumberTwoStepVerification(display);
                }
                return registered.Error;
            }
            registered.Value.Dispose();
        }
        var phone = await FetchPhoneAsync(phoneNumberId, token, ct);
        if (phone.IsFailure) return phone.Error;
        var payment = await HasPaymentAsync(wabaId, token, ct);
        if (payment.IsFailure) return payment.Error;
        return new WhatsAppSignupResult(phoneNumberId, token, pin, phone.Value.DisplayNumber,
            phone.Value.VerifiedName, payment.Value, phone.Value.QualityRating, wabaId);
    }

    private async Task<Result<(Domain.ValueObjects.PhoneNumber DisplayNumber, string? VerifiedName, WhatsAppQualityRating QualityRating)>> FetchPhoneAsync(
        string phoneNumberId, string token, CancellationToken ct)
    {
        var phone = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
            Uri.EscapeDataString(phoneNumberId) + "?fields=display_phone_number,verified_name,quality_rating", token, null, null, ct);
        if (phone.IsFailure) return phone.Error;
        using var phoneData = phone.Value;
        var display = WhatsAppMetaPhone.Create(WhatsAppMetaJson.Text(phoneData.RootElement, "display_phone_number"));
        if (display.IsFailure) return WhatsAppErrors.NumberMetaRejected("display_phone_number");
        return (display.Value, WhatsAppMetaJson.Text(phoneData.RootElement, "verified_name"),
            ParseQualityRating(WhatsAppMetaJson.Text(phoneData.RootElement, "quality_rating")));
    }

    private async Task<Result<(bool HasPayment, string? Name)>> FetchWabaMetadataAsync(string wabaId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        var account = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
            Uri.EscapeDataString(wabaId) + "?fields=primary_funding_id,timezone_id,name", token, null, null, ct);
        if (account.IsFailure) return account.Error;
        using var data = account.Value;
        var hasPayment = WhatsAppMetaJson.Text(data.RootElement, "primary_funding_id") is { Length: > 0 };
        var name = WhatsAppMetaJson.Text(data.RootElement, "name");
        return (hasPayment, name);
    }

    private async Task<string> ResolveDisplayForMismatchAsync(string phoneNumberId, string? knownDisplay, string token, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(knownDisplay)) return knownDisplay;
        var phone = await FetchPhoneAsync(phoneNumberId, token, ct);
        return phone.IsSuccess ? phone.Value.DisplayNumber.Value : phoneNumberId;
    }

    private static bool IsMetaCode(Error error, string expectedCode) =>
        error.Code == WhatsAppErrors.NumberMetaRejectedCode
        && error.Metadata?.TryGetValue("metaCode", out var raw) == true
        && string.Equals(raw?.ToString(), expectedCode, StringComparison.Ordinal);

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

    private sealed record CandidateRow(string PhoneNumberId, string DisplayNumber, string? VerifiedName, WhatsAppQualityRating QualityRating);

    private sealed record SelectionPayload(
        string WabaId,
        string? WabaName,
        string AccessToken,
        string[] AllowedPhoneIds,
        Dictionary<string, string> DisplayNumbers,
        Guid UserId,
        Guid? OrganizationId,
        bool IsPlatform,
        Guid? ExpectedChannelId,
        string? ExpectedPhoneNumberId,
        string? ExpectedDisplayNumber,
        DateTime ExpiresAtUtc);
}
