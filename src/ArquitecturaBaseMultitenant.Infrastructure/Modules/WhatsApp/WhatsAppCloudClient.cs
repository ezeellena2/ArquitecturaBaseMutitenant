using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Un único POST de entrega por intento durable. Un archivo primero se sube a /media, donde todavía no hay envío.
/// Clasifica cada falla sin leer
/// más que ese código (ADR 0066):
/// <list type="bullet">
/// <item>no salió (sin conexión, un 429, un código pasajero o una falla antes del POST, al buscar el número o abrir su token):
/// vuelve a la cola, que lo reintenta a los 30 s, dos veces como mucho (<see cref="MaxAttempts"/>);</item>
/// <item>lo definitivo falla con uno de los motivos de <see cref="WhatsAppSendFailures"/>;</item>
/// <item>no se sabe (la espera vencida, la respuesta cortada, un 5xx sin código o una respuesta ilegible): «Sin confirmar»,
/// que no se repite.</item>
/// <item>una difusión de una organización con el módulo apagado o suspendida no se manda: la cola la posterga sin gastar un intento y pide
/// mirar la organización, que la devuelve a la difusión y la retoma cuando vuelve. Lo mismo si su número ya no puede mandar, también si lo
/// desconectaron: sale por otro de la organización o la difusión queda en pausa.</item>
/// <item>tampoco sale el mensaje de una difusión en pausa o cancelada (KAN-54): sacarla de la cola saltea lo que otra copia
/// tiene reservado y lo que no entró en la tanda, así que se mira al mandar, en el alcance de su organización
/// (<see cref="TenantJobRunner"/>, porque la cola corre sin ninguna), y espera como con el módulo apagado.</item>
/// <item>una plantilla Marketing mandada desde un chat mira de nuevo si la persona acepta promociones, porque pudo darse de baja
/// con el mensaje ya en la cola.</item>
/// </list>
/// </summary>
internal sealed partial class WhatsAppCloudClient(HttpClient client, IOptions<WhatsAppOptions> options, TimeProvider clock,
    WhatsAppChannelCredentials? credentials = null, ILogger<WhatsAppCloudClient>? logger = null, IWhatsAppModuleState? module = null,
    WhatsAppBroadcastPacer? pacer = null, TenantJobRunner? tenants = null, ITenantAvailability? availability = null)
{
    /// <summary>El primer envío y dos reintentos: el tope de intentos del canal en la cola.</summary>
    internal const int MaxAttempts = 3;

    /// <summary>El código técnico de lo que quedó «Sin confirmar»: no es un motivo de «No se pudo enviar».</summary>
    internal const string UncertainCode = "WhatsApp.Send.Uncertain";

    /// <summary>El código técnico de la difusión que espera en la cola porque el módulo de su organización está apagado.</summary>
    internal const string ModuleOffCode = WhatsAppBroadcastPermit.ModuleOff;

    /// <summary>El adjunto del chat y su epígrafe esperan si se apaga el módulo de su organización.</summary>
    internal const string ChatModuleOffCode = "WhatsApp.Chat.ModuleOff";

    private const string TechnicalPauseCode = "WhatsApp.Send.TechnicalPause";

    /// <summary>El código técnico de la difusión que espera al próximo segundo UTC por el tope por número.</summary>
    internal const string BroadcastRateLimitCode = "WhatsApp.Broadcast.RateLimited";

    /// <summary>
    /// El código técnico de la difusión que espera en la cola porque su número no es el que manda ahora: está bloqueado (KAN-88),
    /// se desconectó o hay otro antes. Con él se reconoce qué devolver.
    /// </summary>
    internal const string ChannelBlockedCode = WhatsAppBroadcastPermit.ChannelBlocked;

    /// <summary>El código técnico de la difusión que espera en la cola porque está en pausa o cancelada, hasta que su aviso la saca.</summary>
    internal const string BroadcastStoppedCode = WhatsAppBroadcastPermit.Stopped;

    /// <summary>El código técnico de la difusión cuya reserva venció justo antes del POST: no salió y vuelve a la cola.</summary>
    internal const string ReservationEndedCode = "WhatsApp.Broadcast.ReservationEnded";

    public Task<OutboxDeliveryReceipt> SendAsync(WhatsAppOutboundMessage message, CancellationToken ct) => SendAsync(message, null, ct);

    public Task<OutboxDeliveryReceipt> SendAsync(WhatsAppOutboundMessage message, Guid? organizationId, CancellationToken ct) =>
        SendAsync(message, organizationId, null, ct);

    public async Task<OutboxDeliveryReceipt> SendAsync(WhatsAppOutboundMessage message, Guid? organizationId, Guid? outboxMessageId, CancellationToken ct)
    {
        var receipt = await DeliverAsync(message, organizationId, outboxMessageId, ct);
        if (message.BroadcastId is not null && receipt.Outcome == OutboxAttemptOutcome.Deferred && WhatsAppBroadcastPermit.Holds(receipt.SafeCode))
            await RequestBroadcastReviewAsync(message, ct);
        return receipt;
    }

    private async Task<OutboxDeliveryReceipt> DeliverAsync(WhatsAppOutboundMessage message, Guid? organizationId, Guid? outboxMessageId,
        CancellationToken ct)
    {
        // Todo lo de antes del POST lo resuelve el cliente: una excepción que sale de acá la cola la toma como «Sin confirmar».
        // Un mensaje que no se puede armar no sale nunca: falla sin llamar a Meta, como el payload ilegible del correo.
        try { message.Validate(); }
        catch (ArgumentException) { return Definitive(WhatsAppSendFailures.Rejected); }
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (HasExpired(message, nowUtc))
            return LocalExpiry(message);
        if (module?.IsTemporarilyPaused == true) return Pause(message);
        WhatsAppChannelCredential? channel;
        WhatsAppSendingChannelRow? row = null;
        try
        {
            // Desde la E11 el número y el token salen del canal; sin credenciales (pruebas del cliente) vale la configuración.
            if (credentials is null)
                channel = new WhatsAppChannelCredential(message.PhoneNumberId, options.Value.AccessToken);
            else
            {
                row = await credentials.FindRowAsync(message.ChannelId, message.PhoneNumberId, ct);
                if (await CheckServiceReplyAsync(message, row, ct) is { } stopped) return stopped;
                if (row is not null && message.BroadcastOrganizationId is not null
                    && WhatsAppChannel.ResolveStatus(row.Status, row.RestrictedUntilUtc, row.IsPermanentlyRestricted, nowUtc)
                        != WhatsAppNumberStatus.Connected)
                {
                    if (await HoldBroadcastAsync(message, ct) is { } moduleHeld) return moduleHeld;
                    return OutboxDeliveryReceipt.Deferred(ChannelBlockedCode);
                }
                channel = credentials.Unprotect(row);
            }
            if (channel is not null && await CheckFlowPostAsync(message, organizationId, outboxMessageId, row, ct) is { } denied)
                return denied;
        }
        catch (Exception exception)
        {
            // La base que no contesta, un token que este anillo de claves no abre o la espera vencida mientras se lee el canal:
            // Meta no recibió nada. Vuelve a la cola, que puede tomarlo otra copia.
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable);
        }
        if (channel is null) return OutboxDeliveryReceipt.Rejected(WhatsAppSendFailures.ReadOnly, retryable: false);
        if (message.FormNotice is { } notice)
            return await SendFormNoticeAsync(message, notice, organizationId, channel, row, ct);
        if (await HoldBroadcastAsync(message, ct) is { } held) return held;
        if (await PaceBroadcastAsync(message, ct) is { } paced) return paced;
        if (message.FileId is not null)
            return await SendFileAsync(message, channel, row, ct);
        // En los mensajes de texto solo el epígrafe de un audio trae OrganizationId.
        if (await HoldChatAttachmentAsync(message.OrganizationId, ct) is { } captionHeld) return captionHeld;
        return await SendPayloadAsync(message, channel, BuildPayload(message, options.Value.SendArgentineMobilesWithoutNine), ct,
            organizationId, outboxMessageId, row);
    }

    private async Task<OutboxDeliveryReceipt?> CheckServiceReplyAsync(WhatsAppOutboundMessage message, WhatsAppSendingChannelRow? row,
        CancellationToken ct)
    {
        if (row?.OrganizationId is { } owner && availability is not null)
        {
            var state = (await availability.GetAsync(owner, ct)).State;
            if (state == TenantAvailabilityState.Maintenance) return Pause(message);
            if (state != TenantAvailabilityState.Available) return OutboxDeliveryReceipt.Deferred(TechnicalPauseCode);
        }
        if (message.ReplyExpiresAtUtc is not null && row is not null &&
            (row.Status == WhatsAppNumberStatus.ReconnectRequired || row.ServiceQuotaExhausted))
            return Definitive(WhatsAppSendFailures.ReadOnly);
        return null;
    }

    private async Task<OutboxDeliveryReceipt?> CheckFlowPostAsync(WhatsAppOutboundMessage message, Guid? organizationId,
        Guid? outboxMessageId, WhatsAppSendingChannelRow? row, CancellationToken ct)
    {
        Guid? skip = message.ReplyButtons is [var button] && WhatsAppFlowLocationReply.TryParse(button.Id, out var sessionId)
            ? sessionId : null;
        if (message.Flow is null && !message.LocationRequest && skip is null) return null;
        if (tenants is null || organizationId is not { } tenant || outboxMessageId is not { } id
            || row is null || row.OrganizationId != tenant || row.Id != message.ChannelId
            || message.OrganizationId is { } declared && declared != tenant)
            return Definitive(WhatsAppSendFailures.NotAllowed);

        var allowed = await tenants.RunInScopeAsync(tenant, (services, token) =>
            services.GetRequiredService<IWhatsAppFlowDeliveryService>().CheckAsync(id, message, skip, token), ct);
        if (allowed.IsFailure) return Retry(WhatsAppSendFailures.Unavailable);
        return allowed.Value ? null : Definitive(WhatsAppSendFailures.NotAllowed);
    }

    private async Task<OutboxDeliveryReceipt> SendPayloadAsync(WhatsAppOutboundMessage message, WhatsAppChannelCredential channel,
        object payload, CancellationToken ct, Guid? organizationId = null, Guid? outboxMessageId = null, WhatsAppSendingChannelRow? row = null)
    {
        // La preparación de medios y las comprobaciones asíncronas pueden cruzar el plazo sellado.
        if (HasExpired(message, clock.GetUtcNow().UtcDateTime))
            return LocalExpiry(message, channel.PhoneNumberId);

        using var request = new HttpRequestMessage(HttpMethod.Post,
            options.Value.GraphApiVersion + "/" + Uri.EscapeDataString(channel.PhoneNumberId) + "/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", channel.Token);
        request.Content = JsonContent.Create(payload);
        if (message.AssistantManaged && await BeginAssistantPostAsync(message, row, organizationId, outboxMessageId, ct) is { } denied)
            return denied;
        if (message.BroadcastId is not null && await CheckBroadcastPostAsync(message, organizationId, outboxMessageId, ct) is { } blocked)
            return blocked;
        if (await CheckPromotionPostAsync(message, organizationId, outboxMessageId, ct) is { } withdrawn)
            return withdrawn;
        // La autorización anterior puede haber esperado bloqueos hasta cerrar la ventana o empezar otro corte.
        if (HasExpired(message, clock.GetUtcNow().UtcDateTime))
            return LocalExpiry(message, channel.PhoneNumberId);
        if (module?.IsTemporarilyPaused == true) return Pause(message);
        try
        {
            using var response = await client.SendAsync(request, ct);
            var body = await ReadJsonAsync(response, ct);
            if (response.IsSuccessStatusCode)
                // Sin el id, Meta pudo haberlo mandado igual: no se sabe, y no se repite.
                return MessageIdOf(body) is { } wamid
                    ? OutboxDeliveryReceipt.Accepted(wamid.Length > TextLimits.Description ? null : wamid, channel.PhoneNumberId, message.Kind.ToString())
                    : OutboxDeliveryReceipt.Uncertain(UncertainCode);
            var code = ErrorCodeOf(body);
            // Un 5xx sin código de Meta (un proxy, una caída a mitad de camino) no dice si lo procesó.
            if (code is null && (int)response.StatusCode >= 500) return OutboxDeliveryReceipt.Uncertain(UncertainCode);
            return Classify(response.StatusCode, code, channel.PhoneNumberId);
        }
        catch (Exception exception) when (ExternalHttpFailureClassifier.TryClassify(exception, CancellationToken.None, out var failure))
        {
            // DNS/conexión/TLS o rechazo previo de resiliencia no llegaron a Meta; respuesta cortada o espera vencida quedan inciertas.
            return failure is ExternalHttpFailureKind.ConnectFailure or ExternalHttpFailureKind.ResilienceRejected
                ? OutboxDeliveryReceipt.Rejected(WhatsAppSendFailures.Unavailable, retryable: true, channel.PhoneNumberId)
                : OutboxDeliveryReceipt.Uncertain(UncertainCode);
        }
    }

    private async Task<OutboxDeliveryReceipt?> BeginAssistantPostAsync(WhatsAppOutboundMessage message, WhatsAppSendingChannelRow? row,
        Guid? organizationId, Guid? outboxMessageId, CancellationToken ct)
    {
        if (tenants is null || organizationId is not { } tenant || outboxMessageId is not { } messageId)
            return Definitive(WhatsAppSendFailures.ReadOnly);
        try
        {
            Guid? channelId = row is not null && row.OrganizationId == tenant && row.PhoneNumberId == message.PhoneNumberId
                && row.Id == message.ChannelId && (message.OrganizationId is null || message.OrganizationId == tenant) ? row.Id : null;
            var ready = await tenants.RunInScopeAsync(tenant, (services, token) =>
                services.GetRequiredService<IWhatsAppAssistantDeliveryService>().BeginAsync(messageId, message, channelId, token), ct);
            if (ready.IsFailure) return Retry(WhatsAppSendFailures.Unavailable);
            return ready.Value ? null : Definitive(WhatsAppSendFailures.ReadOnly);
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable);
        }
    }

    private async Task<OutboxDeliveryReceipt> SendFileAsync(WhatsAppOutboundMessage message, WhatsAppChannelCredential channel,
        WhatsAppSendingChannelRow? row, CancellationToken ct)
    {
        if (tenants is null || row is null || row.OrganizationId != message.OrganizationId || string.IsNullOrWhiteSpace(channel.Token))
            return Definitive(WhatsAppSendFailures.Rejected, channel.PhoneNumberId);
        if (await HoldChatAttachmentAsync(message.OrganizationId, ct) is { } uploadHeld) return uploadHeld;
        var accessToken = channel.Token;

        (WhatsAppMediaUploadResult? Upload, string? FileName) prepared;
        try
        {
            prepared = await tenants.RunInScopeAsync(message.OrganizationId,
                (services, token) => UploadFileAsync(services, message, channel.PhoneNumberId, accessToken, token), ct);
        }
        catch (Exception exception)
        {
            // Ni la lectura del objeto ni su /media pueden haber enviado un mensaje a la persona.
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable, channel.PhoneNumberId);
        }

        if (prepared.Upload is null) return Definitive(WhatsAppSendFailures.Rejected, channel.PhoneNumberId);
        if (prepared.Upload is not { Outcome: WhatsAppMediaOutcome.Success, MediaId: { } mediaId } || ct.IsCancellationRequested)
            return Retry(WhatsAppSendFailures.Unavailable, channel.PhoneNumberId);
        if (message.DeliveryExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
            return Definitive(WhatsAppSendFailures.WindowClosed, channel.PhoneNumberId);
        if (await HoldChatAttachmentAsync(message.OrganizationId, ct) is { } sendHeld) return sendHeld;

        var payload = BuildFilePayload(message, mediaId, prepared.FileName!, options.Value.SendArgentineMobilesWithoutNine);
        return await SendPayloadAsync(message, channel, payload, ct);
    }

    private static async Task<(WhatsAppMediaUploadResult? Upload, string? FileName)> UploadFileAsync(IServiceProvider services,
        WhatsAppOutboundMessage message, string phoneNumberId, string accessToken, CancellationToken ct)
    {
        var file = await services.GetRequiredService<IStoredFileReader>().FindActiveAsync(WhatsAppChatMediaPolicy.Use, message.FileId!.Value, ct);
        if (file is null || WhatsAppChatMediaPolicy.Find(file.MediaType) is not { } type || type.Kind != message.FileKind)
            return (null, null);

        var name = FileNamePolicy.ForDownload(file.FileName, file.MediaType, "file");
        var media = services.GetRequiredService<IWhatsAppMediaClient>();
        var content = await services.GetRequiredService<IFileStore>().OpenReadAsync(file.StorageKey, ct);
        if (content is null) return (null, null);

        return (await media.UploadAsync(phoneNumberId, accessToken, content, file.MediaType, name, ct), name);
    }

    internal static JsonObject BuildFilePayload(WhatsAppOutboundMessage message, string mediaId, string fileName, bool argentinaWithoutNine)
    {
        var type = message.FileKind!.Value.ToString().ToLowerInvariant();
        var file = new JsonObject { ["id"] = mediaId };
        if (message.FileKind != WhatsAppMediaKind.Audio && message.FileCaption is { } caption) file["caption"] = caption;
        if (message.FileKind == WhatsAppMediaKind.Document) file["filename"] = fileName;
        return new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = RecipientOf(message, argentinaWithoutNine),
            ["type"] = type,
            [type] = file,
        };
    }

    private static OutboxDeliveryReceipt Pause(WhatsAppOutboundMessage message) =>
        OutboxDeliveryReceipt.Deferred(TechnicalPauseCode, pausedReplyExpiresAtUtc: message.ReplyExpiresAtUtc);

    private static OutboxDeliveryReceipt LocalExpiry(WhatsAppOutboundMessage message, string? scope = null) =>
        message.ReplyExpiresAtUtc is not null
            ? OutboxDeliveryReceipt.ExpiredLocally(ExpiredBeforePost(message), scope)
            : Definitive(ExpiredBeforePost(message), scope);

    private static bool HasExpired(WhatsAppOutboundMessage message, DateTime nowUtc) =>
        message.ReplyExpiresAtUtc <= nowUtc || message.DeliveryExpiresAtUtc <= nowUtc;

    private static string RecipientOf(WhatsAppOutboundMessage message, bool argentinaWithoutNine)
    {
        var to = message.To.TrimStart('+');
        return argentinaWithoutNine && to.StartsWith("549", StringComparison.Ordinal) ? "54" + to[3..] : to;
    }

    /// <summary>
    /// Manda el código de Meta, que gana sobre el estado: el 3, por ejemplo, llega con un 500 y no es pasajero. Los de límite
    /// («Throttling errors» de la Cloud API: 4, 80007, 130429, 131048 y 131056) y el mantenimiento temporal de la cuenta
    /// (131057) se reintentan; el 131049 (tope de promociones por persona) falla con motivo propio. De un 5xx solo se
    /// reintentan los que Meta pide reintentar (131000, 131016, 2 y 133004). Sin un código conocido decide el estado: un 401
    /// es el token, un 403 un permiso y un 429 un límite, que se reintenta.
    /// </summary>
    internal static OutboxDeliveryReceipt Classify(HttpStatusCode status, int? code, string? providerScope = null)
    {
        var serverError = (int)status >= 500;
        if (WhatsAppSendFailures.ForMetaError(code, serverError) is { } failure)
        {
            return WhatsAppSendFailures.IsTemporaryMetaError(code, serverError)
                ? Retry(failure, providerScope)
                : Definitive(failure, providerScope);
        }
        return status switch
        {
            HttpStatusCode.Unauthorized => Definitive(WhatsAppSendFailures.TokenInvalid, providerScope),
            HttpStatusCode.Forbidden => Definitive(WhatsAppSendFailures.PermissionMissing, providerScope),
            HttpStatusCode.TooManyRequests => Retry(WhatsAppSendFailures.RateLimited, providerScope),
            _ => Definitive(WhatsAppSendFailures.Rejected, providerScope),
        };
    }

    /// <summary>
    /// Con el módulo de su organización apagado, o con su difusión en pausa o cancelada, la difusión espera. Si no se sabe (no
    /// contestan la caché ni la base), también: una excepción que saliera de acá la cola la tomaría como «Sin confirmar». El
    /// módulo sale de la caché de las habilitaciones, sin una consulta por mensaje; la difusión, de su fila.
    /// </summary>
    private async Task<OutboxDeliveryReceipt?> HoldBroadcastAsync(WhatsAppOutboundMessage message, CancellationToken ct)
    {
        if (message.BroadcastOrganizationId is not { } organizationId) return null;
        if (module is not null && !await CheckAsync(() => module.IsEnabledAsync(organizationId, ct), unknown: false))
            return OutboxDeliveryReceipt.Deferred(ModuleOffCode);
        return message.BroadcastId is { } broadcastId && tenants is not null
            && await CheckAsync(() => IsStoppedAsync(tenants, organizationId, broadcastId, ct), unknown: true)
            ? OutboxDeliveryReceipt.Deferred(BroadcastStoppedCode)
            : null;
    }

    private async Task<OutboxDeliveryReceipt?> HoldChatAttachmentAsync(Guid? organizationId, CancellationToken ct)
    {
        if (organizationId is not { } tenantId) return null;
        return module is null || !await CheckAsync(() => module.IsEnabledAsync(tenantId, ct), unknown: false)
            ? OutboxDeliveryReceipt.Deferred(ChatModuleOffCode)
            : null;
    }

    // La cola corre sin organización: la difusión se lee en un alcance propio de la suya, como los trabajos de fondo.
    private static async Task<bool> IsStoppedAsync(TenantJobRunner tenants, Guid organizationId, Guid broadcastId, CancellationToken ct)
    {
        var stopped = false;
        await tenants.RunForTenantAsync(organizationId, async (services, token) =>
            stopped = await services.GetRequiredService<IWhatsAppBroadcastReader>().IsStoppedAsync(broadcastId, token), ct);
        return stopped;
    }

    private async Task<bool> CheckAsync(Func<Task<bool>> check, bool unknown)
    {
        try
        {
            return await check();
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return unknown;
        }
    }

    private async Task<OutboxDeliveryReceipt?> PaceBroadcastAsync(WhatsAppOutboundMessage message, CancellationToken ct)
    {
        if (message.BroadcastOrganizationId is null || pacer is null) return null;
        try
        {
            return await pacer.TryAcquireAsync(message, ct) is { } delay
                ? OutboxDeliveryReceipt.Deferred(BroadcastRateLimitCode, delay)
                : null;
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return OutboxDeliveryReceipt.Deferred(BroadcastRateLimitCode, TimeSpan.FromSeconds(1));
        }
    }

    private static OutboxDeliveryReceipt Definitive(string code, string? providerScope = null) =>
        OutboxDeliveryReceipt.Rejected(code, retryable: false, providerScope);

    private static OutboxDeliveryReceipt Retry(string code, string? providerScope = null) =>
        OutboxDeliveryReceipt.Rejected(code, retryable: true, providerScope);

    /// <summary>Un cuerpo que no es JSON (la página de error de un proxy) no es una excepción: decide el estado.</summary>
    private static async Task<JsonElement?> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return document.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    // { "messages": [ { "id": "wamid...." } ] }. Un id que no entra en la columna sale igual, sin poder seguirlo.
    private static string? MessageIdOf(JsonElement? body) =>
        body is { } root && WhatsAppMetaJson.TryArray(root, "messages", out var messages) && messages.GetArrayLength() > 0
        && WhatsAppMetaJson.Text(messages[0], "id") is { } wamid && !string.IsNullOrWhiteSpace(wamid) ? wamid : null;

    // { "error": { "code": 131047, ... } }. El mensaje y los detalles de Meta no se leen: pueden repetir lo que se mandó.
    private static int? ErrorCodeOf(JsonElement? body) =>
        body is { } root ? WhatsAppMetaJson.ReadError(root).Code : null;

    internal static object BuildPayload(WhatsAppOutboundMessage message, bool argentinaWithoutNine = false)
    {
        message.Validate();
        var to = RecipientOf(message, argentinaWithoutNine);
        if (message.Body is not null)
        {
            if (message.LocationRequest)
                return new
                {
                    messaging_product = "whatsapp",
                    recipient_type = "individual",
                    to,
                    type = "interactive",
                    interactive = new { type = "location_request_message", body = new { text = message.Body }, action = new { name = "send_location" } },
                };
            if (message.Kind == ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppMessageKind.Text)
                return new { messaging_product = "whatsapp", recipient_type = "individual", to, type = "text", text = new { body = message.Body } };
            var interactive = new System.Text.Json.Nodes.JsonObject
            {
                ["type"] = message.Flow is not null ? "flow" : message.LinkUrl is not null ? "cta_url" : message.ListRows is not null ? "list" : "button",
                ["body"] = new System.Text.Json.Nodes.JsonObject { ["text"] = message.Body },
            };
            if (message.Footer is not null) interactive["footer"] = new System.Text.Json.Nodes.JsonObject { ["text"] = message.Footer };
            interactive["action"] = message.Flow is { } flow
                ? BuildFlowAction(flow)
                : message.LinkUrl is not null
                ? new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = "cta_url",
                    ["parameters"] = new System.Text.Json.Nodes.JsonObject
                    { ["display_text"] = message.LinkLabel, ["url"] = message.LinkUrl }
                }
                : message.ListRows is { } rows
                ? new System.Text.Json.Nodes.JsonObject
                {
                    ["button"] = message.ListButton,
                    ["sections"] = new System.Text.Json.Nodes.JsonArray(
                    new System.Text.Json.Nodes.JsonObject
                    {
                        ["rows"] = new System.Text.Json.Nodes.JsonArray([.. rows.Select(row =>
                        (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["id"] = row.Id, ["title"] = row.Title })])
                    })
                }
                : new System.Text.Json.Nodes.JsonObject
                {
                    ["buttons"] = new System.Text.Json.Nodes.JsonArray(
                    [.. (message.ReplyButtons ?? []).Select(button => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                        { ["type"] = "reply", ["reply"] = new System.Text.Json.Nodes.JsonObject { ["id"] = button.Id, ["title"] = button.Title } })])
                };
            return new { messaging_product = "whatsapp", recipient_type = "individual", to, type = "interactive", interactive };
        }
        return BuildTemplatePayload(message, to);
    }

    private static object BuildTemplatePayload(WhatsAppOutboundMessage message, string to, string? documentId = null, string? fileName = null)
    {
        var components = new List<object>();
        if (documentId is not null)
            components.Add(new { type = "header", parameters = new[] { new { type = "document", document = new { id = documentId, filename = fileName } } } });
        if (message.BodyParameters.Count > 0)
            components.Add(new { type = "body", parameters = message.BodyParameters.Select(value => new { type = "text", text = value }).ToArray() });
        if (message.ButtonParameter is not null)
            components.Add(new { type = "button", sub_type = "url", index = "0", parameters = new[] { new { type = "text", text = value(message.ButtonParameter) } } });
        // «No recibir más» de una Marketing: la respuesta trae este identificador y no el texto del botón.
        if (message.QuickReplyPayload is not null)
            components.Add(new { type = "button", sub_type = "quick_reply", index = "0", parameters = new[] { new { type = "payload", payload = message.QuickReplyPayload } } });
        return new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to,
            type = "template",
            template = new { name = message.TemplateName, language = new { code = message.Language }, components }
        };

        static string value(string v) => v;
    }

    private static System.Text.Json.Nodes.JsonObject BuildFlowAction(WhatsAppOutboundFlow flow)
    {
        var parameters = new System.Text.Json.Nodes.JsonObject
        {
            ["flow_message_version"] = "3",
        };
        if (!string.IsNullOrWhiteSpace(flow.FlowId))
        {
            parameters["flow_id"] = flow.FlowId;
        }
        else
        {
            parameters["flow_name"] = flow.FlowName;
        }

        parameters["flow_token"] = flow.FlowToken;
        parameters["flow_cta"] = flow.FlowCta;
        parameters["flow_action"] = "navigate";

        var actionPayload = new System.Text.Json.Nodes.JsonObject
        {
            ["screen"] = flow.Screen,
        };
        // T14: un mensaje sin datos no lleva data (prefill_FORM:{} rompe la apertura en Android).
        if (!string.IsNullOrWhiteSpace(flow.DataJson)
            && System.Text.Json.Nodes.JsonNode.Parse(flow.DataJson) is System.Text.Json.Nodes.JsonObject { Count: > 0 } dataNode)
        {
            actionPayload["data"] = dataNode;
        }

        parameters["flow_action_payload"] = actionPayload;
        return new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = "flow",
            ["parameters"] = parameters,
        };
    }
}
