using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

/// <summary>
/// Controles del recorrido de la E11: un número de organización sin Meta, lo que escribe la persona, el turno del bot con el
/// worker real y lo que salió de la conversación, sin textos. Cada escenario solo ve su número y su teléfono.
/// </summary>
public sealed partial class WhatsAppBrowserControl
{
    public const string OrganizationNumberPrefix = "browser-fixture-org-";
    private const string OrganizationWabaPrefix = "browser-waba-";
    public const string OrganizationDisplayNumber = "+5491134567700";
    internal const string OrganizationToken = "browser-fixture-org-token";
    private readonly Dictionary<string, OrganizationNumber> _organizationNumbers = new(StringComparer.Ordinal);

    /// <summary>
    /// La cuenta de Meta de un escenario, como su número: una cuenta tiene una sola dueña, así que dos escenarios con
    /// organizaciones distintas no pueden compartirla. Entra en el tope de Meta (<see cref="WhatsAppTextLimits.MetaIdentifier"/>,
    /// el que exige el alta) con cualquier escenario, porque los formularios publicados y las plantillas guardan la cuenta con ese
    /// tope: con el prefijo y «walkthrough-e14-1440» (33) la publicación de un formulario quedaba en «Preparing».
    /// </summary>
    public static string OrganizationWabaId(string scenario) => OrganizationWabaPrefix
        + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(scenario)))[..(WhatsAppTextLimits.MetaIdentifier - OrganizationWabaPrefix.Length)];

    private async Task<object> OrganizationAsync(WhatsAppBrowserRequest request, ScenarioCursor scenario, HttpClient client,
        DateTime nowUtc, CancellationToken ct)
    {
        if (request.Kind == "orgNumber")
        {
            var numberId = await OrganizationNumberAsync(request, ct);
            var menuEnabled = _services.GetRequiredService<Predicate<WhatsAppChat>>() == RecorridoWhatsAppModule.Menu;
            if (menuEnabled && request.ReuseScenario is null &&
                request.Scenario is "walkthrough-fotos-1440-0" or "walkthrough-fotos-390-0")
            {
                using var scope = _services.CreateScope();
                var sender = scope.ServiceProvider.GetServices<IChannelSender>().Single(channel => channel.Key == "whatsapp");
                if (sender is not FlowTokenRecordingSender)
                    throw new InvalidOperationException("The attachment walkthrough requires simulated WhatsApp.");
                _services.GetRequiredService<SimulatedAttachmentMenus>().Enable(request.TenantId!.Value);
            }
            return new
            {
                numberId,
                menuEnabled,
                photosEnabled = _services.GetRequiredService<Predicate<PrepareWhatsAppFormDocument>>()(
                    new PrepareWhatsAppFormDocument(request.TenantId, Guid.NewGuid(), Guid.NewGuid())),
            };
        }
        if (!_organizationNumbers.TryGetValue(request.Scenario, out var number))
            throw new InvalidOperationException("Fixture scenario has no organization number.");
        return request.Kind switch
        {
            "orgInbound" => new { status = await OrganizationInboundAsync(request, number, scenario, client, nowUtc, ct) },
            "orgProcess" => await OrganizationProcessAsync(number, scenario, ct),
            "orgDeliver" => await OrganizationDeliverAsync(number, scenario, ct),
            "orgFormReply" => new { status = await OrganizationFormReplyAsync(request, number, scenario, client, nowUtc, ct) },
            "orgInboundPhoto" or "orgInboundAudio" or "orgInboundReceipt" or "orgInboundUnknownDocument" => new { status = await OrganizationInboundMediaAsync(number, scenario, request.Kind, client, nowUtc, ct) },
            "orgLostFormReply" => new { status = await OrganizationLostFormReplyAsync(number, scenario, client, nowUtc, ct) },
            _ => await OrganizationOutboundAsync(number, scenario, ct),
        };
    }

    /// <summary>
    /// Un número Connected con el creador real (token cifrado y su evento), sin pasar por Meta. Su bot atiende todos los
    /// días de 00:00 a 23:59 en la zona de la organización, ofrece vincular la cuenta y no tiene menú. El módulo no se toca.
    /// </summary>
    private async Task<Guid> OrganizationNumberAsync(WhatsAppBrowserRequest request, CancellationToken ct)
    {
        var tenantId = request.TenantId!.Value;
        if (_organizationNumbers.TryGetValue(request.Scenario, out var known))
            return known.TenantId == tenantId ? known.ChannelId : throw new InvalidOperationException("Fixture scenario owns another organization.");
        if (request.ReuseScenario is { } source)
        {
            if (!_organizationNumbers.TryGetValue(source, out var existingNumber) || existingNumber.TenantId != tenantId)
                throw new InvalidOperationException("Only the number of a scenario in the same fixture organization can be reused.");
            _organizationNumbers.Add(request.Scenario, existingNumber);
            return existingNumber.ChannelId;
        }
        var phoneNumberId = OrganizationNumberPrefix + request.Scenario;
        var wabaId = OrganizationWabaId(request.Scenario);
        var channelId = await ConnectOrganizationNumberAsync(_services, tenantId, phoneNumberId, wabaId, ct);
        _organizationNumbers.Add(request.Scenario, new OrganizationNumber(tenantId, channelId, phoneNumberId, wabaId));
        return channelId;
    }

    /// <summary>
    /// Un número Connected de esa organización con el creador real (token cifrado y su evento), sin pasar por Meta, y su bot
    /// atendiendo todo el día. Lo usan el recorrido (E11) y la prueba de carga (E18, KAN-728), siempre en Testing.
    /// </summary>
    public static async Task<Guid> ConnectOrganizationNumberAsync(IServiceProvider rootServices, Guid tenantId, string phoneNumberId,
        string wabaId, CancellationToken ct)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (!services.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing"))
            throw new InvalidOperationException("Fixture requires Testing.");
        var tenant = await services.GetRequiredService<ApplicationDbContext>().Tenants.AsNoTracking()
            .SingleOrDefaultAsync(value => value.Id == tenantId, ct);
        if (tenant is not { Kind: TenantKind.Business }) throw new InvalidOperationException("Fixture organization not found.");
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            var channels = services.GetRequiredService<IWhatsAppChannelRepository>();
            await channels.LockNumberAsync(phoneNumberId, work);
            if (await channels.GetActiveAsync(phoneNumberId, work) is { } existing)
                return existing.OrganizationId == tenantId ? Result.Success(existing.Id) : Result.Failure<Guid>(WhatsAppErrors.NumberAlreadyConnected);
            var channel = await services.GetRequiredService<WhatsAppChannelCreator>().ConnectOrganizationAsync(null,
                new WhatsAppSignupInput("browser-fixture-code", phoneNumberId, wabaId, Coexistence: false),
                new WhatsAppSignupResult(phoneNumberId, OrganizationToken, null, PhoneNumber.Create(OrganizationDisplayNumber).Value,
                    "Fixture", HasPayment: true), work);
            if (channel.IsFailure) return Result.Failure<Guid>(channel.Error);
            var channelId = channel.Value.Channel.Id;
            var bot = await services.GetRequiredService<WhatsAppBotResolver>().OrganizationAsync(channelId, work);
            var configured = bot.Update(bot.Welcome, bot.OutOfHours, bot.TimeZoneId,
                Enum.GetValues<DayOfWeek>().Select(day => new WhatsAppBotHours(day, new TimeOnly(0, 0), new TimeOnly(23, 59))), [],
                askPromotions: false, offerAccountLink: true, employeesTeamId: null);
            if (configured.IsFailure) return Result.Failure<Guid>(configured.Error);
            services.GetRequiredService<IWhatsAppBotRepository>().Add(bot);
            return Result.Success(channelId);
        }, CommitPolicy.OnSuccess, ct);
        if (created.IsFailure) throw new InvalidOperationException("Fixture organization number was not created.");
        return created.Value;
    }

    /// <summary>Lo que escribe o toca la persona, firmado como Meta al webhook real del número de la organización.</summary>
    private async Task<int> OrganizationInboundAsync(WhatsAppBrowserRequest request, OrganizationNumber number, ScenarioCursor scenario,
        HttpClient client, DateTime nowUtc, CancellationToken ct)
    {
        var message = new Dictionary<string, object>
        {
            ["from"] = scenario.Phone[1..],
            ["id"] = "wamid.fixture.org." + Guid.NewGuid().ToString("N"),
            ["timestamp"] = MessageTimestamp(nowUtc),
        };
        if (request.Text is { } text) { message["type"] = "text"; message["text"] = new { body = text }; }
        else
        {
            var reply = request.Reply!;
            // Lo que eligió llega con el texto que vio, como en WhatsApp.
            var menu = WhatsAppAssistantButtonPayload.TryRead(reply.Id, out _, out _) ||
                WhatsAppDocumentChoicePayload.TryRead(reply.Id, out _, out _);
            var title = menu
                ? scenario.DeliveredChoices.GetValueOrDefault(reply.Id) ?? throw new InvalidOperationException("Choice was not delivered to this scenario.")
                : (await BotTurnsAsync(number, scenario, ct)).SelectMany(Choices).LastOrDefault(choice => choice.Id == reply.Id)?.Title ?? reply.Id;
            if (reply.Id == BotButtons.Unsubscribe) { message["type"] = "button"; message["button"] = new { payload = reply.Id, text = title }; }
            else
            {
                message["type"] = "interactive";
                message["interactive"] = reply.Type == "list"
                    ? new Dictionary<string, object> { ["type"] = "list_reply", ["list_reply"] = new { id = reply.Id, title } }
                    : new Dictionary<string, object> { ["type"] = "button_reply", ["button_reply"] = new { id = reply.Id, title } };
            }
        }
        return await PostOrganizationWebhookAsync(number, message, client, ct);
    }

    private static async Task<int> PostOrganizationWebhookAsync(OrganizationNumber number, Dictionary<string, object> item,
        HttpClient client, CancellationToken ct, string collection = "messages")
    {
        var payload = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = number.WabaId, changes = new[] { new
            {
                field = "messages", value = new Dictionary<string, object>
                {
                    ["messaging_product"] = "whatsapp",
                    ["metadata"] = new { display_phone_number = OrganizationDisplayNumber[1..], phone_number_id = number.PhoneNumberId },
                    [collection] = new[] { item },
                },
            } } } },
        });
        using var webhook = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        webhook.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(AppSecret), Encoding.UTF8.GetBytes(payload))));
        using var response = await client.SendAsync(webhook, ct);
        return (int)response.StatusCode;
    }

    /// <summary>
    /// Despacha exclusivamente los envíos pendientes del chat de este escenario por <see cref="FlowTokenRecordingSender"/>,
    /// registrando los <c>flow_token</c> emitidos sin tocar los <c>OutboxMessages</c> de otros escenarios ni exponer secretos.
    /// </summary>
    private async Task<object> OrganizationDeliverAsync(OrganizationNumber number, ScenarioCursor scenario, CancellationToken ct)
    {
        var messages = new List<object>();
        var (delivered, flows) = await DeliverScenarioOutboxAsync(number, scenario, ct, messages);
        object? lastFlow = null;
        if (flows.Count > 0)
        {
            var index = flows.Count - 1;
            var latest = flows[index];
            JsonElement? data = null;
            if (!string.IsNullOrEmpty(latest.DataJson))
            {
                using var document = JsonDocument.Parse(latest.DataJson);
                data = document.RootElement.Clone();
            }

            lastFlow = new
            {
                index,
                body = latest.Body,
                flowCta = latest.FlowCta,
                screen = latest.Screen,
                flowId = latest.FlowId,
                flowName = latest.FlowName,
                data,
            };
        }

        return new { delivered, flowsCount = flows.Count, lastFlow, messages };
    }

    /// <summary>
    /// Envía un <c>interactive.nfm_reply</c> firmado como Meta al webhook real usando el <c>flow_token</c> que registró
    /// <see cref="FlowTokenRecordingSender"/> para este escenario (entregando antes cualquier envío pendiente del propio chat).
    /// </summary>
    private async Task<int> OrganizationFormReplyAsync(WhatsAppBrowserRequest request, OrganizationNumber number, ScenarioCursor scenario,
        HttpClient client, DateTime nowUtc, CancellationToken ct)
    {
        var (_, flows) = await DeliverScenarioOutboxAsync(number, scenario, ct);
        if (flows.Count == 0)
            throw new InvalidOperationException("Fixture scenario has no sent Flow to answer.");

        var index = request.FlowIndex ?? (flows.Count - 1);
        if (index < 0 || index >= flows.Count)
            throw new InvalidOperationException("Fixture Flow index is out of range for this scenario.");

        var target = flows[index];
        var responsePayload = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["flow_token"] = target.FlowToken,
        };
        foreach (var (rawKey, value) in request.Answers!)
        {
            var normalizedKey = WhatsAppBrowserRequest.NormalizeAnswerKey(rawKey);
            responsePayload[normalizedKey] = value;
        }
        if (request.Files is { Count: > 0 } files) AddFixtureFiles(responsePayload, number, files);

        var message = new Dictionary<string, object>
        {
            ["from"] = scenario.Phone[1..],
            ["id"] = "wamid.fixture.flow." + Guid.NewGuid().ToString("N"),
            ["timestamp"] = MessageTimestamp(nowUtc),
            ["type"] = "interactive",
            ["interactive"] = new Dictionary<string, object>
            {
                ["type"] = "nfm_reply",
                ["nfm_reply"] = new
                {
                    name = "flow",
                    body = "Sent",
                    response_json = JsonSerializer.Serialize(responsePayload),
                },
            },
        };
        return await PostOrganizationWebhookAsync(number, message, client, ct);
    }

    private async Task<(int Delivered, IReadOnlyList<FlowTokenRecordingSender.RecordedFlow> Flows)> DeliverScenarioOutboxAsync(
        OrganizationNumber number,
        ScenarioCursor scenario,
        CancellationToken ct,
        List<object>? messages = null)
    {
        var sender = _services.GetService<FlowTokenRecordingSender>()
            ?? throw new InvalidOperationException("Fixture flow sender is not registered.");

        Guid[] pendingIds;
        await using (var readScope = _services.CreateAsyncScope())
        {
            var readServices = readScope.ServiceProvider;
            using var entered = readServices.GetRequiredService<ITenantScope>().Enter(number.TenantId);
            var db = readServices.GetRequiredService<ApplicationDbContext>();
            pendingIds = await (
                from message in Messages(db, number, scenario)
                where message.OutboxMessageId != null
                join outbox in db.OutboxMessages.AsNoTracking() on message.OutboxMessageId equals outbox.Id
                from action in db.Set<WhatsAppAssistantAction>().AsNoTracking()
                    .Where(item => item.OutboxMessageId == outbox.Id).DefaultIfEmpty()
                where outbox.Status == OutboxStatus.Pending
                orderby message.CreatedAtUtc, action.Position, message.Id
                select outbox.Id).ToArrayAsync(ct);
        }

        var delivered = 0;
        var protector = _services.GetRequiredService<IPayloadProtector>();
        var clock = _services.GetRequiredService<TimeProvider>();
        foreach (var outboxId in pendingIds)
        {
            var leaseId = Guid.NewGuid();
            string? encryptedPayload = null;
            await using (var claimScope = _services.CreateAsyncScope())
            {
                var claimServices = claimScope.ServiceProvider;
                var db = claimServices.GetRequiredService<ApplicationDbContext>();
                var stepNowUtc = clock.GetUtcNow().UtcDateTime;
                var claimed = await claimServices.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
                {
                    var row = await db.OutboxMessages.SingleOrDefaultAsync(value => value.Id == outboxId, token);
                    if (row is null || row.TryClaim(leaseId, stepNowUtc, TimeSpan.FromMinutes(1), maxAttempts: 3) != OutboxClaimResult.Claimed)
                        return Result.Success(false);
                    encryptedPayload = row.EncryptedPayload;
                    return Result.Success(true);
                }, CommitPolicy.OnSuccess, ct);
                if (claimed.IsFailure || !claimed.Value || string.IsNullOrEmpty(encryptedPayload)) continue;
            }

            var payload = protector.Unprotect(encryptedPayload);
            var outbound = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload);
            if (outbound is null || outbound.PhoneNumberId != number.PhoneNumberId || outbound.To != scenario.Phone ||
                outbound.OrganizationId is { } organization && organization != number.TenantId ||
                outbound.ChannelId is { } channel && channel != number.ChannelId)
                throw new InvalidOperationException("Fixture outbox destination does not belong to the scenario.");
            var allowed = !outbound.AssistantManaged || await BeginAssistantAsync(number, outboxId, outbound, ct);
            var receipt = allowed
                ? await sender.SendWithReceiptAsync(payload, ct)
                : OutboxDeliveryReceipt.Rejected(WhatsAppSendFailures.ReadOnly, retryable: false);
            await using (var completeScope = _services.CreateAsyncScope())
            {
                var completed = await completeScope.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                    .CompleteAsync(outboxId, leaseId, receipt, ct);
                if (completed.IsFailure)
                    throw new InvalidOperationException("Fixture outbox completion failed.");
            }

            if (!receipt.IsAccepted) continue;
            delivered++;
            if (outbound is { AssistantManaged: true, Flow: null, FileId: null, IsAuthentication: false })
            {
                var buttons = outbound.ReplyButtons ?? [];
                var list = outbound.ListRows ?? [];
                foreach (var choice in buttons.Concat(list)) scenario.DeliveredChoices[choice.Id] = choice.Title;
                messages?.Add(new { text = outbound.Body, buttons, list });
            }
        }

        return (delivered, sender.ListFlows(number.PhoneNumberId, scenario.Phone, scenario.SinceUtc));
    }

    // El doble sustituye el transporte. La aplicación decide si el envío sigue autorizado y registra el intento.
    private async Task<bool> BeginAssistantAsync(OrganizationNumber number, Guid outboxId, WhatsAppOutboundMessage message, CancellationToken ct)
    {
        await using var scope = _services.CreateAsyncScope();
        // El alta del número ya comprobó el tipo de organización. La entrega de adjuntos vuelve a validarlo.
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(number.TenantId, TenantKind.Business);
        var result = await scope.ServiceProvider.GetRequiredService<IWhatsAppAssistantDeliveryService>()
            .BeginAsync(outboxId, message, message.ChannelId, ct);
        if (result.IsFailure) throw new InvalidOperationException("Fixture delivery validation failed.");
        return result.Value;
    }

    /// <summary>
    /// Procesa la cola con el worker real (cada número de organización en su scope, con SetFromAccess) y devuelve el último
    /// turno del bot a ese teléfono: si en un mismo turno mandó varios (la bienvenida y la oferta de vincular), van juntos en
    /// ese orden.
    /// </summary>
    private async Task<object> OrganizationProcessAsync(OrganizationNumber number, ScenarioCursor scenario, CancellationToken ct)
    {
        await _services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(ct);
        var turns = await BotTurnsAsync(number, scenario, ct);
        var last = turns.Count == 0 ? [] : turns[^1];
        return new
        {
            text = last.Count == 0 ? null : string.Join("\n\n", last.Select(message => message.Body)),
            list = last.SelectMany(message => message.ListRows ?? []).Select(row => new { id = row.Id, title = row.Title }).ToArray(),
            buttons = last.SelectMany(message => message.ReplyButtons ?? []).Select(button => new { id = button.Id, title = button.Title }).ToArray(),
        };
    }

    /// <summary>Lo que salió de la conversación (tiene envío en el outbox), sin textos: una nota nunca aparece.</summary>
    private async Task<object> OrganizationOutboundAsync(OrganizationNumber number, ScenarioCursor scenario, CancellationToken ct)
    {
        await using var scope = _services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(number.TenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var rows = await (from message in Messages(db, number, scenario)
                          where message.OutboxMessageId != null
                          from outbox in db.OutboxMessages.AsNoTracking().Where(outbox => outbox.Id == message.OutboxMessageId).DefaultIfEmpty()
                          orderby message.CreatedAtUtc, message.Id
                          select new { message.Kind, message.Status, Outbox = outbox == null ? (OutboxStatus?)null : outbox.Status }).ToArrayAsync(ct);
        return rows.Select(row => new
        {
            kind = row.Kind.ToString(),
            status = (row.Outbox is OutboxStatus.Failed or OutboxStatus.Cancelled ? WhatsAppChatMessageStatus.Failed
                : row.Outbox == OutboxStatus.Sent ? WhatsAppChatMessageStatus.Sent : row.Status).ToString(),
        }).ToArray();
    }

    // Los turnos del bot (lo que salió sin autor) desde el comienzo del escenario, del más viejo al más nuevo. Un turno comparte
    // su instante; dentro de él, la respuesta va antes que las preguntas con botones y la oferta de vincular, al final.
    private async Task<IReadOnlyList<IReadOnlyList<WhatsAppOutboundMessage>>> BotTurnsAsync(OrganizationNumber number, ScenarioCursor scenario,
        CancellationToken ct)
    {
        await using var scope = _services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(number.TenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var sent = await (from message in Messages(db, number, scenario)
                          where message.AuthorUserId == null && message.OutboxMessageId != null
                          join outbox in db.OutboxMessages.AsNoTracking() on message.OutboxMessageId equals outbox.Id
                          where outbox.EncryptedPayload != ""
                          select new { message.CreatedAtUtc, outbox.EncryptedPayload }).ToArrayAsync(ct);
        var protector = services.GetRequiredService<IPayloadProtector>();
        return [.. sent.GroupBy(row => row.CreatedAtUtc).OrderBy(turn => turn.Key).Select(turn => (IReadOnlyList<WhatsAppOutboundMessage>)[.. turn
            .Select(row => JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload))!)
            .Where(message => message.PhoneNumberId == number.PhoneNumberId && message.To == scenario.Phone)
            .OrderBy(message => message.ReplyButtons is { Count: > 0 })
            .ThenBy(message => message.ReplyButtons?.Any(button => button.Id == BotButtons.LinkAccount) == true)])
            .Where(turn => turn.Count > 0)];
    }

    private static IQueryable<WhatsAppChatMessage> Messages(ApplicationDbContext db, OrganizationNumber number, ScenarioCursor scenario)
    {
        var chats = db.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.ChannelId == number.ChannelId && chat.WaId == scenario.Phone)
            .Select(chat => chat.Id);
        return db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => chats.Contains(message.ChatId)
            && message.Direction == WhatsAppMessageDirection.Outbound && message.CreatedAtUtc >= scenario.SinceUtc);
    }

    private static IEnumerable<WhatsAppReplyButton> Choices(IReadOnlyList<WhatsAppOutboundMessage> turn) =>
        turn.SelectMany(message => (message.ListRows ?? []).Concat(message.ReplyButtons ?? []));

    private sealed record OrganizationNumber(Guid TenantId, Guid ChannelId, string PhoneNumberId, string WabaId)
    {
        public override string ToString() => nameof(OrganizationNumber);
    }
}
