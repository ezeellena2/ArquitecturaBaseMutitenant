using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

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
    /// Un número vigente que se vuelve a conectar se registra en Meta con el PIN que ya tiene: con la verificación en dos pasos
    /// puesta, uno nuevo da el error 133005. Sin PIN guardado (coexistencia o configuración), el alta crea uno.
    /// </summary>
    internal async Task<WhatsAppSignupInput> WithStoredPinAsync(WhatsAppSignupInput input, Guid channelId, CancellationToken ct) =>
        !input.Coexistence && await pins.FindAsync(channelId, ct) is { } row
            && protector.TryUnprotect(row.ChannelId, row.EncryptedPin) is { Length: > 0 } pin
            ? input with { Pin = pin }
            : input;

    internal async Task<Result<WhatsAppConnectedChannel>> ConnectOrganizationAsync(Guid? companyId, WhatsAppSignupInput input,
        WhatsAppSignupResult signup, CancellationToken ct)
    {
        var organizationId = tenant.RequiredTenantId;
        await channels.LockNumberAsync(signup.PhoneNumberId, ct);
        if (await channels.GetActiveAsync(signup.PhoneNumberId, ct) is { } active)
        {
            // Se reconecta en el lugar solo el número que se pidió: el que la coexistencia resolvió desde la cuenta puede ser
            // otro número vigente de la organización, y ese sigue siendo 409.
            if (active.OrganizationId != organizationId || input.PhoneNumberId is null) return WhatsAppErrors.NumberAlreadyConnected;
            var unsubscribe = LeftAccount(active, input.WabaId);
            Reconnect(active, companyId, input, signup);
            return Connected(active, input, signup, unsubscribe);
        }
        var zone = (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? WhatsAppChannel.PlatformUsageTimeZoneId;
        var channel = Add(WhatsAppChannel.Connect(organizationId, companyId, signup.PhoneNumberId, input.WabaId, signup.DisplayNumber,
            signup.VerifiedName, input.Coexistence, signup.HasPayment, WhatsAppChannelSource.Signup, zone, clock.GetUtcNow().UtcDateTime), signup);
        return Connected(channel, input, signup, null);
    }

    internal async Task<Result<WhatsAppConnectedChannel>> ConnectPlatformAsync(WhatsAppSignupInput input, WhatsAppSignupResult signup,
        CancellationToken ct)
    {
        await channels.LockNumberAsync(signup.PhoneNumberId, ct);
        var current = await channels.GetPlatformAsync(null, ct);
        var active = await channels.GetActiveAsync(signup.PhoneNumberId, ct);
        if (active is not null && active.Id != current?.Id) return WhatsAppErrors.NumberAlreadyConnected;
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
            input.Coexistence, signup.HasPayment, WhatsAppChannelSource.Signup, WhatsAppChannel.PlatformUsageTimeZoneId, nowUtc), signup);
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
        channel.Reconnect(companyId, input.WabaId, signup.DisplayNumber, signup.VerifiedName, input.Coexistence, signup.HasPayment);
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

/// <summary>Una cuenta de Meta con un token que la administra; nunca se registra.</summary>
internal sealed record WhatsAppWabaAccess(string WabaId, string Token)
{
    public override string ToString() => nameof(WhatsAppWabaAccess);
}
