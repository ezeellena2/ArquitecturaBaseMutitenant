using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Da de alta, reconecta en el lugar o desconecta un número que Meta ya conectó, dentro de la transacción del servicio: bajo el
/// lock del número, revisa que no esté vigente en otro lado, cifra token y PIN, y deja el evento. Si el número deja una cuenta,
/// devuelve sus datos para mirar después del commit si quedó sin números vigentes y, si es así, desuscribirla (KAN-107). Lo que
/// se le pide a Meta después del commit es best-effort: nunca cambia la respuesta y queda en Warning.
/// </summary>
internal sealed partial class WhatsAppChannelCreator(IWhatsAppChannelRepository channels, IWhatsAppChannelReader reader,
    IWhatsAppChannelPinReader pins, IWhatsAppTokenProtector protector, WhatsAppChannelAuditWriter audit, ITenantContext tenant,
    ITenantSettingsReader settings, IWhatsAppGraphClient graph, TimeProvider clock, ILogger<WhatsAppChannelCreator> logger)
{
    private const string Reason = "WhatsApp number connected";
    private const string ReconnectReason = "WhatsApp number reconnected";

    /// <summary>
    /// Un número propio (vigente o desconectado antes en la misma Organización o en Plataforma) se registra en Meta con el PIN
    /// que ya tiene: con la verificación en dos pasos puesta, uno nuevo da el error 133005 (KAN-287).
    /// </summary>
    private async Task<WhatsAppSignupInput> WithStoredPinAsync(WhatsAppSignupInput input, Guid? organizationId, CancellationToken ct) =>
        !input.Coexistence && (input.PhoneNumberId ?? input.ExpectedPhoneNumberId) is { Length: > 0 } phoneNumberId
            && await pins.FindLatestAsync(organizationId, phoneNumberId, ct) is { } row
            && protector.TryUnprotect(row.ChannelId, row.EncryptedPin) is { Length: > 0 } pin
            ? input with { Pin = pin }
            : input;

    internal static Error? ConflictFor(UniqueConstraintViolationException exception) => exception.ConstraintName switch
    {
        WhatsAppUniqueKeys.ActiveChannelNumber => WhatsAppErrors.NumberAlreadyConnected,
        WhatsAppUniqueKeys.ActiveWabaOwner => WhatsAppErrors.WabaAlreadyConnected,
        _ => null,
    };

    /// <summary>
    /// Valida antes de canjear el código de 30 s en Meta que ni el número ni la cuenta pertenezcan a otra organización
    /// o a Plataforma, y adjunta el PIN guardado cuando se reconecta el mismo número propio.
    /// </summary>
    internal Task<Result<WhatsAppSignupStep>> ExecuteOrganizationSignupAsync(ConnectWhatsAppNumberRequest request, CancellationToken ct) =>
        StartOrFinishAsync(tenant.RequiredTenantId, request.Code, request.PhoneNumberId, request.WabaId,
            request.Coexistence ?? false, request.ExpectedChannelId, request.SelectionToken, request.SelectedPhoneNumberId, ct);

    internal Task<Result<WhatsAppSignupStep>> ExecutePlatformSignupAsync(ConnectPlatformWhatsAppNumberRequest request, CancellationToken ct) =>
        StartOrFinishAsync(null, request.Code, request.PhoneNumberId, request.WabaId,
            request.Coexistence ?? false, request.ExpectedChannelId, request.SelectionToken, request.SelectedPhoneNumberId, ct);

    internal async Task<Result<WhatsAppChannelCheckOutcome>> ProbeCheckAsync(Guid channelId, string wabaId, string phoneNumberId,
        byte[] encryptedToken, CancellationToken ct)
    {
        // Un token que no se puede descifrar es de esta copia (sus claves), no de Meta: transitorio, como en el envío.
        var token = protector.TryUnprotect(channelId, encryptedToken);
        if (string.IsNullOrWhiteSpace(token))
            return WhatsAppErrors.NumberMetaRejected("unavailable");
        var checkedResult = await graph.CheckChannelAsync(wabaId, phoneNumberId, token, ct);
        if (checkedResult.IsFailure)
            return WhatsAppMetaErrors.IsTokenInvalid(checkedResult.Error)
                ? WhatsAppChannelCheckOutcome.TokenInvalid()
                : checkedResult.Error;
        return WhatsAppChannelCheckOutcome.Valid(checkedResult.Value.HasPayment, checkedResult.Value.QualityRating);
    }

    internal bool ApplyCheck(WhatsAppChannel channel, WhatsAppChannelCheckOutcome outcome)
    {
        var beforeStatus = channel.Status;
        var beforeQuality = channel.QualityRating;
        if (!outcome.IsTokenValid)
        {
            if (!channel.MarkReconnectRequired()) return false;
            channels.MarkUpdated(channel);
            audit.Record(channel, "WhatsApp number connection expired", WhatsAppChannelAuditWriter.Status(beforeStatus, channel.Status));
            return true;
        }
        if (!channel.ApplyCheck(outcome.HasPayment, outcome.QualityRating, clock.GetUtcNow().UtcDateTime)) return false;
        channels.MarkUpdated(channel);
        var changes = WhatsAppChannelAuditWriter.Status(beforeStatus, channel.Status);
        changes.AddEnum("whatsappQualityRating", beforeQuality, channel.QualityRating);
        audit.Record(channel, "WhatsApp number status checked", changes);
        return true;
    }

    private async Task<Result<WhatsAppSignupStep>> StartOrFinishAsync(Guid? organizationId, string? code, string? phoneNumberId,
        string? wabaId, bool coexistence, Guid? expectedChannelId, string? selectionToken, string? selectedPhoneNumberId, CancellationToken ct)
    {
        string? expectedPhoneNumberId = null;
        string? expectedDisplayNumber = null;
        if (expectedChannelId is { } expectedId)
        {
            if (await reader.FindSendingAsync(expectedId, string.Empty, ct) is not { } expected
                || expected.Status == WhatsAppNumberStatus.Disconnected
                || expected.OrganizationId != organizationId)
                return WhatsAppErrors.NumberNotFound;
            expectedPhoneNumberId = expected.PhoneNumberId;
            expectedDisplayNumber = organizationId is not null
                ? (await reader.FindOrganizationAsync(expectedId, clock.GetUtcNow().UtcDateTime, ct))?.DisplayNumber ?? expected.PhoneNumberId
                : (await reader.FindPlatformStateAsync(ct))?.DisplayNumber ?? expected.PhoneNumberId;
        }

        if (!string.IsNullOrWhiteSpace(selectionToken))
        {
            if (audit.CurrentUserId is not { } currentUserId) return WhatsAppErrors.NumberSelectionInvalid;
            var selectionInput = new WhatsAppSignupSelectionInput(selectionToken.Trim(), selectedPhoneNumberId!.Trim(),
                organizationId is null, currentUserId, organizationId, expectedChannelId);
            var finished = await graph.FinishSelectionAsync(selectionInput, ct);
            if (finished.IsFailure) return finished.Error;
            // El número que se reconecta es el sellado en el paso 1, no el que repite (o no) el pedido.
            var (selected, sealedChannelId) = (finished.Value.Connected, finished.Value.ExpectedChannelId);
            var resolvedWabaId = selected.WabaId ?? string.Empty;
            if (await reader.FindSendingAsync(null, selected.PhoneNumberId, ct) is { } existingNumber
                && (existingNumber.OrganizationId != organizationId || existingNumber.Id != sealedChannelId))
                return WhatsAppErrors.NumberAlreadyConnected;
            if (!string.IsNullOrWhiteSpace(resolvedWabaId)
                && await reader.FindWabaOwnerAsync(resolvedWabaId, ct) is { } wabaOwner
                && !wabaOwner.IsOwnedBy(organizationId))
                return WhatsAppErrors.WabaAlreadyConnected;
            var normalizedInput = new WhatsAppSignupInput(string.Empty, selected.PhoneNumberId, resolvedWabaId, Coexistence: true,
                IsPlatform: organizationId is null, UserId: currentUserId, OrganizationId: organizationId, ExpectedChannelId: sealedChannelId);
            return new WhatsAppSignupStep(normalizedInput, selected, null, FromSelection: true);
        }

        var input = new WhatsAppSignupInput(code!, TextNormalizer.Clean(phoneNumberId), wabaId!.Trim(), coexistence,
            IsPlatform: organizationId is null, UserId: audit.CurrentUserId, OrganizationId: organizationId,
            ExpectedChannelId: expectedChannelId, ExpectedPhoneNumberId: expectedPhoneNumberId, ExpectedDisplayNumber: expectedDisplayNumber);
        var prepared = await PrepareSignupAsync(input, organizationId, ct);
        if (prepared.IsFailure) return prepared.Error;
        input = prepared.Value;
        var started = await graph.StartSignupAsync(input, async (ids, token) =>
        {
            // El número que se reconecta sigue activo (por ejemplo, en ReconnectRequired), pero es el que se elige: no se ofrece como ocupado.
            var connected = new HashSet<string>(await reader.ListActivePhoneIdsAsync(ids, token), StringComparer.Ordinal);
            if (input.ExpectedPhoneNumberId is { } expected) connected.Remove(expected);
            return (IReadOnlySet<string>)connected;
        }, ct);
        if (started.IsFailure) return started.Error;
        return started.Value.Selection is { } selection
            ? new WhatsAppSignupStep(input, null, selection, FromSelection: false)
            : new WhatsAppSignupStep(input, started.Value.Connected, null, FromSelection: false);
    }

    private async Task<Result<WhatsAppSignupInput>> PrepareSignupAsync(WhatsAppSignupInput input, Guid? organizationId, CancellationToken ct)
    {
        if (input.PhoneNumberId is { } known && await reader.FindSendingAsync(null, known, ct) is { } existing
            && existing.OrganizationId != organizationId)
            return WhatsAppErrors.NumberAlreadyConnected;
        if (await reader.FindWabaOwnerAsync(input.WabaId, ct) is { } owner && !owner.IsOwnedBy(organizationId))
            return WhatsAppErrors.WabaAlreadyConnected;
        return await WithStoredPinAsync(input, organizationId, ct);
    }

    internal async Task<Result<WhatsAppConnectedChannel>> ConnectOrganizationAsync(Guid? companyId, WhatsAppSignupInput input,
        WhatsAppSignupResult signup, CancellationToken ct, bool fromSelection = false)
    {
        var organizationId = tenant.RequiredTenantId;
        await channels.LockConnectionAsync(signup.PhoneNumberId, input.WabaId, includePlatform: false, ct);
        if (await channels.GetActiveAsync(signup.PhoneNumberId, ct) is { } active)
        {
            // Se reconecta en el lugar solo el número esperado o pedido explícitamente en paso 1; en selección múltiple o coexistencia
            // anónima de alta nueva, un número ya conectado responde 409 salvo que venga ExpectedChannelId.
            if (active.OrganizationId != organizationId
                || (input.ExpectedChannelId is { } expectedId && active.Id != expectedId)
                || (input.ExpectedChannelId is null && (fromSelection || input.PhoneNumberId is null)))
                return WhatsAppErrors.NumberAlreadyConnected;
            if (!string.IsNullOrWhiteSpace(input.WabaId)
                && (await channels.ListActiveByWabaAsync(input.WabaId, ct)).Any(other => other.OrganizationId != organizationId))
                return WhatsAppErrors.WabaAlreadyConnected;
            var unsubscribe = LeftAccount(active, input.WabaId);
            Reconnect(active, companyId, input, signup);
            return Connected(active, input, signup, unsubscribe);
        }
        // El número que se reconectaba se desconectó durante el alta: no se suma como uno nuevo (Plataforma responde igual).
        if (input.ExpectedChannelId is not null) return WhatsAppErrors.NumberNotFound;
        if (!string.IsNullOrWhiteSpace(input.WabaId)
            && (await channels.ListActiveByWabaAsync(input.WabaId, ct)).Any(other => other.OrganizationId != organizationId))
            return WhatsAppErrors.WabaAlreadyConnected;
        var zone = (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? WhatsAppChannel.PlatformUsageTimeZoneId;
        var channel = Add(WhatsAppChannel.Connect(organizationId, companyId, signup.PhoneNumberId, input.WabaId, signup.DisplayNumber,
            signup.VerifiedName, input.Coexistence, signup.HasPayment, WhatsAppChannelSource.Signup, zone,
            clock.GetUtcNow().UtcDateTime, signup.QualityRating), signup);
        return Connected(channel, input, signup, null);
    }

    internal async Task<Result<WhatsAppConnectedChannel>> ConnectPlatformAsync(WhatsAppSignupInput input, WhatsAppSignupResult signup,
        CancellationToken ct, bool fromSelection = false)
    {
        await channels.LockConnectionAsync(signup.PhoneNumberId, input.WabaId, includePlatform: true, ct);
        var current = await channels.GetPlatformAsync(null, ct);
        var active = await channels.GetActiveAsync(signup.PhoneNumberId, ct);
        if (active is not null && active.Id != current?.Id) return WhatsAppErrors.NumberAlreadyConnected;
        if (input.ExpectedChannelId is { } expectedId && (current is null || current.Id != expectedId))
            return WhatsAppErrors.NumberNotFound;
        if (fromSelection && input.ExpectedChannelId is null && current is not null && current.PhoneNumberId == signup.PhoneNumberId)
            return WhatsAppErrors.NumberAlreadyConnected;
        if (!string.IsNullOrWhiteSpace(input.WabaId)
            && (await channels.ListActiveByWabaAsync(input.WabaId, ct)).Any(other => other.OrganizationId is not null))
            return WhatsAppErrors.WabaAlreadyConnected;
        if (current is not null && current.PhoneNumberId == signup.PhoneNumberId)
        {
            var sameUnsubscribe = LeftAccount(current, input.WabaId);
            Reconnect(current, null, input, signup);
            return Connected(current, input, signup, sameUnsubscribe);
        }
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        WhatsAppWabaAccess? unsubscribe = null;
        if (current is not null)
            unsubscribe = Disconnect(current, Reason, input.WabaId);
        var channel = Add(WhatsAppChannel.Connect(null, null, signup.PhoneNumberId, input.WabaId, signup.DisplayNumber, signup.VerifiedName,
            input.Coexistence, signup.HasPayment, WhatsAppChannelSource.Signup, WhatsAppChannel.PlatformUsageTimeZoneId,
            nowUtc, signup.QualityRating), signup);
        return Connected(channel, input, signup, unsubscribe);
    }

    internal WhatsAppWabaAccess? Disconnect(WhatsAppChannel channel, string reason, string? replacementWabaId = null)
    {
        var unsubscribe = LeftAccount(channel, replacementWabaId);
        var before = channel.Status;
        channel.Disconnect(clock.GetUtcNow().UtcDateTime);
        channels.MarkUpdated(channel);
        audit.Record(channel, reason, WhatsAppChannelAuditWriter.Status(before, channel.Status));
        return unsubscribe;
    }

    /// <summary>A quién atiende el número: a toda la organización o a una empresa.</summary>
    internal void ServeCompany(WhatsAppChannel channel, Guid? companyId)
    {
        var changes = new SecurityEventChanges();
        changes.AddBoolean("whatsappNumberServesCompany", channel.CompanyId is not null, companyId is not null);
        channel.ServeCompany(companyId);
        channels.MarkUpdated(channel);
        audit.Record(channel, "WhatsApp number company changed", changes);
    }

    /// <summary>
    /// Después del commit del alta vuelve a suscribir su cuenta (se puede repetir): la baja del último número de esa cuenta que
    /// corrió a la par pudo desuscribirla entre la suscripción del alta y su commit.
    /// </summary>
    internal Task EnsureSubscribedAsync(WhatsAppConnectedChannel connected, CancellationToken ct) =>
        BestEffortAsync(async () =>
        {
            var subscribed = await graph.SubscribeAsync(connected.Account.WabaId, connected.Account.Token, ct);
            if (subscribed.IsFailure) LogMetaFailed(logger, "subscribe", subscribed.Error.Code, MetaCode(subscribed.Error));
        }, ct);

    /// <summary>
    /// Después del commit desuscribe la cuenta que dejó el número, si quedó sin números vigentes. Lo mira recién acá, con lo
    /// confirmado (KAN-107): dos bajas a la par de los dos últimos números de una cuenta, o una baja y el cambio de cuenta del
    /// otro, se ven vigentes uno al otro dentro de sus transacciones, y la que se confirma última es la que la desuscribe. Si un
    /// alta de otro número de esa cuenta se confirmó mientras tanto, la vuelve a suscribir: así una baja y un alta a la par nunca
    /// dejan sin webhook al que quedó.
    /// </summary>
    internal async Task TryUnsubscribeAsync(WhatsAppWabaAccess? unsubscribe, CancellationToken ct)
    {
        if (unsubscribe is null) return;
        await BestEffortAsync(async () =>
        {
            if (await reader.HasActiveAccountAsync(unsubscribe.WabaId, ct)) return;
            var unsubscribed = await graph.UnsubscribeAsync(unsubscribe.WabaId, unsubscribe.Token, ct);
            if (unsubscribed.IsFailure)
            {
                LogMetaFailed(logger, "unsubscribe", unsubscribed.Error.Code, MetaCode(unsubscribed.Error));
                return;
            }
            if (!await reader.HasActiveAccountAsync(unsubscribe.WabaId, ct)) return;
            var subscribed = await graph.SubscribeAsync(unsubscribe.WabaId, unsubscribe.Token, ct);
            if (subscribed.IsFailure) LogMetaFailed(logger, "resubscribe", subscribed.Error.Code, MetaCode(subscribed.Error));
        }, ct);
    }

    private async Task BestEffortAsync(Func<Task> work, CancellationToken ct)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // El pedido se cortó después del commit: lo local ya quedó y no hay nada que avisar.
        }
        catch (Exception exception)
        {
            LogMetaException(logger, exception.GetType().Name);
        }
    }

    /// <summary>
    /// La cuenta que deja el número (se desconecta o pasa a otra), con su token, para decidir después del commit si quedó sin
    /// números vigentes; null si se queda en la misma o no hay token. Dentro de la transacción no se decide: otra baja a la par
    /// todavía se vería vigente.
    /// </summary>
    private WhatsAppWabaAccess? LeftAccount(WhatsAppChannel channel, string? replacementWabaId) =>
        string.IsNullOrWhiteSpace(channel.WabaId)
            || string.Equals(channel.WabaId, replacementWabaId, StringComparison.Ordinal)
            || channel.EncryptedToken is not { Length: > 0 }
            || protector.TryUnprotect(channel.Id, channel.EncryptedToken) is not { Length: > 0 } token
            ? null
            : new WhatsAppWabaAccess(channel.WabaId, token);

    private WhatsAppChannel Add(WhatsAppChannel channel, WhatsAppSignupResult signup)
    {
        channel.ProtectSecrets(protector.Protect(channel.Id, signup.Token), signup.Pin is null ? null : protector.Protect(channel.Id, signup.Pin));
        channels.Add(channel);
        audit.Record(channel, Reason, WhatsAppChannelAuditWriter.Status(null, channel.Status));
        return channel;
    }

    private void Reconnect(WhatsAppChannel channel, Guid? companyId, WhatsAppSignupInput input, WhatsAppSignupResult signup)
    {
        var (status, company, waba, coexistence) = (channel.Status, channel.CompanyId, channel.WabaId, channel.Coexistence);
        channel.Reconnect(companyId, input.WabaId, signup.DisplayNumber, signup.VerifiedName, input.Coexistence, signup.HasPayment,
            clock.GetUtcNow().UtcDateTime, signup.QualityRating);
        // La coexistencia no registra: el PIN que el número ya tiene en Meta se conserva para cuando vuelva a registrarse.
        channel.ProtectSecrets(protector.Protect(channel.Id, signup.Token),
            signup.Pin is null ? channel.EncryptedPin : protector.Protect(channel.Id, signup.Pin));
        channels.MarkUpdated(channel);
        // La evidencia lleva marcas, nunca la empresa, la cuenta ni el número: cambió o no.
        var changes = WhatsAppChannelAuditWriter.Status(status, channel.Status);
        changes.AddBoolean("whatsappNumberServesCompany", company is not null, channel.CompanyId is not null);
        if (company != channel.CompanyId) changes.AddBoolean("whatsappNumberCompanyChanged", false, true);
        if (!string.Equals(waba, channel.WabaId, StringComparison.Ordinal)) changes.AddBoolean("whatsappAccountChanged", false, true);
        changes.AddBoolean("whatsappCoexistence", coexistence, channel.Coexistence);
        audit.Record(channel, ReconnectReason, changes);
    }

    private static WhatsAppConnectedChannel Connected(WhatsAppChannel channel, WhatsAppSignupInput input, WhatsAppSignupResult signup,
        WhatsAppWabaAccess? unsubscribe) =>
        new(channel, new WhatsAppWabaAccess(input.WabaId, signup.Token), unsubscribe);

    private static string MetaCode(Error error) =>
        error.Metadata?.TryGetValue("metaCode", out var code) == true && code is string text ? text : "none";

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Best-effort WhatsApp WABA {Step} after commit returned {ErrorCode} ({MetaCode})")]
    private static partial void LogMetaFailed(ILogger logger, string step, string errorCode, string metaCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort WhatsApp WABA call after commit failed: {ExceptionType}")]
    private static partial void LogMetaException(ILogger logger, string exceptionType);
}

/// <summary>El número guardado, la cuenta del alta para volver a suscribirla y la anterior para desuscribir, si quedó sin números.</summary>
internal sealed record WhatsAppConnectedChannel(WhatsAppChannel Channel, WhatsAppWabaAccess Account, WhatsAppWabaAccess? Unsubscribe);

internal sealed record WhatsAppSignupStep(WhatsAppSignupInput Input, WhatsAppSignupResult? Connected,
    WhatsAppNumberSelectionResponse? Selection, bool FromSelection)
{
    public override string ToString() => nameof(WhatsAppSignupStep);
}

internal readonly record struct WhatsAppChannelCheckOutcome(bool IsTokenValid, bool HasPayment, WhatsAppQualityRating QualityRating)
{
    internal static WhatsAppChannelCheckOutcome TokenInvalid() => new(false, false, WhatsAppQualityRating.Unknown);
    internal static WhatsAppChannelCheckOutcome Valid(bool hasPayment, WhatsAppQualityRating qualityRating) => new(true, hasPayment, qualityRating);
}

/// <summary>Una cuenta de Meta con un token que la administra; nunca se registra.</summary>
internal sealed record WhatsAppWabaAccess(string WabaId, string Token)
{
    public override string ToString() => nameof(WhatsAppWabaAccess);
}
