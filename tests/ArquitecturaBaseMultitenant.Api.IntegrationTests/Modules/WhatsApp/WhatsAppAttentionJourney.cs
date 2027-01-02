using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Arma lo que necesitan las pruebas de atención: el alta de Meta simulada, el módulo prendido y un webhook firmado.</summary>
internal static class WhatsAppAttentionJourney
{
    internal const string AppSecret = "attention-webhook-secret";
    internal const string Token = "graph-secret-token-0001";

    internal static WebApplicationFactory<Program> Host(ApiFactory factory, FakeGraph graph, CapturedLogs? logs = null,
        IReadOnlyDictionary<string, string>? settings = null, FakeTemplates? templates = null) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("WhatsApp:AppId", "app-fixture");
        builder.UseSetting("WhatsApp:EmbeddedSignupConfigId", "config-fixture");
        builder.UseSetting("WhatsApp:AppSecret", AppSecret);
        builder.UseSetting("WhatsApp:VerifyToken", "attention-verify");
        builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>()) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppGraphClient>();
            services.AddSingleton<IWhatsAppGraphClient>(graph);
            // Las plantillas nunca van a Meta en las pruebas, y los Flows tampoco: un host que consume puede recibir la señal que dejó otra
            // prueba de la misma base.
            services.RemoveAll<IWhatsAppTemplateClient>();
            services.AddSingleton<IWhatsAppTemplateClient>(templates ?? new FakeTemplates());
            services.RemoveAll<IWhatsAppFlowClient>();
            services.AddSingleton<IWhatsAppFlowClient>(new WhatsAppFlowDeprecationTests.FakeFlowClient());
            if (logs is not null) services.AddSingleton<ILoggerProvider>(logs);
        });
    });

    /// <summary>Evita llamadas reales al Cloud API si el outbox corre en segundo plano durante una prueba de atención o webhooks.</summary>
    internal static WebApplicationFactory<Program> WithFakeCloud(this WebApplicationFactory<Program> host) =>
        host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => new AcceptedCloudHandler())));

    private sealed class AcceptedCloudHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            });
    }

    internal static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Una organización con su Dueño (que recibe los permisos de WhatsApp) y el módulo prendido.</summary>
    internal static async Task<(AccountJourney Owner, Guid TenantId)> OrganizationAsync(WebApplicationFactory<Program> factory, WebApplicationFactory<Program> host,
        HttpClient client, CancellationToken ct, bool enable = true)
    {
        var owner = await AccountJourney.RegisterAsync(host, client, ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "WhatsApp " + Guid.NewGuid().ToString("N")[..8], ct);
        if (enable) await EnableAsync(factory, tenant, ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, tenant);
        return (owner, tenant);
    }

    internal static async Task EnableAsync(WebApplicationFactory<Program> factory, Guid tenantId, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(tenantId, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "WhatsApp attention fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
    }

    /// <summary>Apaga el módulo de la organización con el host que va a trabajar: su commit invalida la caché de ese host.</summary>
    internal static Task DisableAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct) =>
        DisableAsync(host, tenantId, WhatsAppFeature.Key, ct);

    internal static Task DisableAsync(WebApplicationFactory<Program> host, Guid tenantId, string module, CancellationToken ct) =>
        SetEnabledAsync(host, tenantId, module, false, ct);

    internal static async Task SetEnabledAsync(WebApplicationFactory<Program> host, Guid tenantId, string module, bool enabled, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            var feature = await services.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .SingleAsync(value => value.TenantId == tenantId && value.FeatureKey == module, c);
            Assert.True(feature.Update(enabled, feature.Source, null).IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "WhatsApp attention fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    /// <summary>Gasta los mensajes de servicio gratis del mes de ese número (D1): sin medio de pago, ya no puede responder.</summary>
    internal static async Task SpendFreeServiceQuotaAsync(IServiceProvider root, Guid channelId, CancellationToken ct)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            var channels = services.GetRequiredService<IWhatsAppChannelRepository>();
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var channel = (await channels.GetAsync(channelId, c))!;
            var month = WhatsAppChannel.UsageMonth(services.GetRequiredService<ITimeZoneService>().ConvertToLocal(nowUtc, channel.UsageTimeZoneId));
            var usage = await channels.GetUsageAsync(channelId, month, c);
            if (usage is null)
            {
                usage = WhatsAppChannelUsage.Create(channelId, month);
                channels.Add(usage);
            }
            while (usage.ServiceDelivered < WhatsAppFeature.FreeServiceMessagesPerMonth) usage.RecordDelivered("service", "free");
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    internal static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body, CancellationToken ct, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return client.SendAsync(request, ct);
    }

    internal static Task<HttpResponseMessage> ConnectAsync(HttpClient client, string phoneNumberId, CancellationToken ct, string? key = null,
        Guid? companyId = null) =>
        PostAsync(client, "/api/organization/whatsapp/numbers",
            new { code = "signup-code-" + phoneNumberId, phoneNumberId, wabaId = "waba-" + phoneNumberId, companyId, coexistence = false }, ct, key);

    internal static async Task<JsonElement> JsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.Clone();
    }

    internal static async Task<HttpResponseMessage> WebhookAsync(HttpClient client, string body, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(AppSecret),
            Encoding.UTF8.GetBytes(body))).ToLowerInvariant());
        return await client.SendAsync(request, ct);
    }

    internal static string Statuses(string phoneNumberId, params object[] statuses) => JsonSerializer.Serialize(new
    {
        @object = "whatsapp_business_account",
        entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
        {
            messaging_product = "whatsapp",
            metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
            statuses,
        } } } } },
    });

    internal static object Status(string wamid, string status, string? category = null, string? type = null, int? error = null) => new
    {
        id = wamid,
        status,
        recipient_id = "5491155550000",
        timestamp = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
        pricing = category is null ? null : new { billable = type == "regular", pricing_model = "PMP", type, category },
        errors = error is null ? null : new[] { new { code = error } },
    };

    /// <summary>Un cliente le escribe un texto al número (con la hora de Meta que se pida) y el procesador lo atiende.</summary>
    internal static async Task ReceiveAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId, string from, string text,
        CancellationToken ct, DateTimeOffset? at = null, string? replyId = null)
    {
        var wamid = "wamid.journey." + Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                messages = new[] { new
                {
                    from = from.TrimStart('+'), id = wamid, type = replyId is null ? "text" : "interactive", text = new { body = text },
                    interactive = new { type = "button_reply", button_reply = new { id = replyId, title = text } },
                    timestamp = (at ?? TimeProvider.System.GetUtcNow()).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                } },
            } } } } },
        });
        using var received = await WebhookAsync(client, body, ct);
        Assert.Equal(System.Net.HttpStatusCode.OK, received.StatusCode);
        await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(ct);
        await WaitUntilReleasedAsync(host, wamid, ct);
    }

    /// <summary>
    /// Con la entrada en segundo plano (<c>WhatsApp:ProcessInboundInBackground</c>), el oyente de <c>whatsappinbound</c> puede tomar
    /// el mensaje antes que el drenaje directo, que entonces no lo encuentra y vuelve enseguida: se espera a que nadie lo tenga
    /// tomado, así lo que hizo el oyente ya está confirmado cuando el test sigue.
    /// </summary>
    private static async Task WaitUntilReleasedAsync(WebApplicationFactory<Program> host, string wamid, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        while (true)
        {
            await using (var scope = host.Services.CreateAsyncScope())
            {
                // Con «FOR UPDATE» la lectura espera a la reserva que todavía no se confirmó: sin eso se la ve libre y el test sigue
                // antes de que el mensaje exista para nadie.
                var leases = await scope.ServiceProvider.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.Persistence.ApplicationDbContext>()
                    .Database.SqlQuery<Guid?>($"""SELECT "LeaseId" AS "Value" FROM identity."WhatsAppMessages" WHERE "Wamid" = {wamid} FOR UPDATE""")
                    .ToListAsync(ct);
                if (leases.TrueForAll(lease => lease is null)) return;
            }

            Assert.True(TimeProvider.System.GetUtcNow() < deadline, $"The inbound message {wamid} is still leased after 30 s.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }
    }

    /// <summary>Corre una vez el procesador de la cola durable de la entrada (lo entrante, los ecos y los fallos de una organización).</summary>
    internal static Task ProcessInboundAsync(WebApplicationFactory<Program> host, CancellationToken ct) =>
        host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(ct);

    /// <summary>Los motivos de los fallos que el webhook dejó en la cola durable y todavía no se anotaron, por wamid.</summary>
    internal static async Task<IReadOnlyDictionary<string, string?>> PendingDeliveryFailuresAsync(WebApplicationFactory<Program> host,
        IReadOnlyCollection<string> wamids, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.Persistence.ApplicationDbContext>()
            .Set<WhatsAppMessage>().AsNoTracking()
            .Where(value => value.EventType == WhatsAppMessage.DeliveryFailureEventType && value.ProcessedAtUtc == null
                && wamids.Contains(value.Wamid))
            .ToDictionaryAsync(value => value.Wamid, value => value.FailureReason, ct);
    }

    /// <summary>Un móvil de AMBA que el webhook acepta: un abonado que empieza con 0 o con 1 no es válido y se descartaría.</summary>
    internal static string NewPhone() => "+54911" + RandomNumberGenerator.GetInt32(30_000_000, 59_999_999)
        .ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static string NewNumberId() => "pn" + RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>El alta de Meta simulada: cuenta las llamadas y responde con un token que nunca debe aparecer en una respuesta ni en un log.</summary>
internal sealed class FakeGraph : IWhatsAppGraphClient
{
    /// <summary>El error de Meta cuando el PIN de la verificación en dos pasos no es el que el número ya tiene.</summary>
    internal const string PinMismatch = "133005";

    private int pins = 100_000;
    public int Signups;
    public bool HasPayment { get; set; } = true;
    public WhatsAppQualityRating QualityRating { get; set; } = WhatsAppQualityRating.Unknown;
    public string Token { get; set; } = WhatsAppAttentionJourney.Token;
    public string VerifiedName { get; set; } = "Negocio verificado";
    public string? WabaName { get; set; } = "Cuenta verificada";
    public Error? Failure { get; set; }
    public Error? CheckFailure { get; set; }
    public Error? UnsubscribeFailure { get; set; }
    public bool ThrowOnUnsubscribe { get; set; }
    /// <summary>Como Meta con la verificación en dos pasos: un número registrado pide su mismo PIN (133005 si no).</summary>
    public bool TwoStepVerification { get; set; }
    /// <summary>Cuando una WABA en coexistencia devuelve varios números sin elegir uno todavía (KAN-109).</summary>
    public IReadOnlyList<(string PhoneNumberId, string DisplayNumber, string? VerifiedName)>? MultiNumbers { get; set; }
    /// <summary>Corre en el alta después de suscribir la cuenta, antes de volver: lo que pasa a la par del alta.</summary>
    public Func<WhatsAppSignupInput, Task>? DuringSignup { get; set; }
    /// <summary>Corre antes de que Meta desuscriba la cuenta: lo que pasa a la par de la baja.</summary>
    public Func<string, Task>? BeforeUnsubscribe { get; set; }
    public ConcurrentQueue<string> Unsubscribed { get; } = new();
    public ConcurrentQueue<string> Subscribed { get; } = new();
    /// <summary>El PIN con el que quedó registrado cada número.</summary>
    public ConcurrentDictionary<string, string> RegisteredPins { get; } = new(StringComparer.Ordinal);
    private ConcurrentDictionary<string, bool> Subscriptions { get; } = new(StringComparer.Ordinal);
    private ConcurrentDictionary<string, FakeSelectionState> PendingSelections { get; } = new(StringComparer.Ordinal);

    /// <summary>Si la app quedó suscripta a la cuenta: la suscriben el alta y la resuscripción, y la saca la baja.</summary>
    public bool IsSubscribed(string wabaId) => Subscriptions.TryGetValue(wabaId, out var subscribed) && subscribed;

    private async Task<Result<WhatsAppSignupResult>> CompleteSignupAsync(WhatsAppSignupInput input)
    {
        var phoneNumberId = input.PhoneNumberId ?? "pn" + string.Concat(input.WabaId.Where(char.IsAsciiDigit));
        if (input.ExpectedPhoneNumberId is { } expectedId && !string.Equals(phoneNumberId, expectedId, StringComparison.Ordinal))
        {
            var mismatch = DisplayOf(phoneNumberId);
            return WhatsAppErrors.NumberReconnectMismatch(mismatch.Value, input.ExpectedDisplayNumber ?? expectedId);
        }
        Interlocked.Increment(ref Signups);
        if (Failure is { } failure) return Result.Failure<WhatsAppSignupResult>(failure);
        Subscriptions[input.WabaId] = true;
        var display = DisplayOf(phoneNumberId);
        string? pin = null;
        if (!input.Coexistence)
        {
            pin = input.Pin ?? Interlocked.Increment(ref pins).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (TwoStepVerification && RegisteredPins.TryGetValue(phoneNumberId, out var registered) && registered != pin)
                return WhatsAppErrors.NumberTwoStepVerification(display.Value);
            RegisteredPins[phoneNumberId] = pin;
        }
        if (DuringSignup is { } during) await during(input);
        return new WhatsAppSignupResult(phoneNumberId, Token, pin, display, VerifiedName, HasPayment, QualityRating, input.WabaId);
    }

    public async Task<Result<WhatsAppSignupStartOutcome>> StartSignupAsync(WhatsAppSignupInput input,
        Func<IReadOnlyCollection<string>, CancellationToken, Task<IReadOnlySet<string>>> findConnectedPhoneIds, CancellationToken ct)
    {
        if (Failure is { } failure) return Result.Failure<WhatsAppSignupStartOutcome>(failure);
        if (input.Coexistence && input.PhoneNumberId is null && MultiNumbers is { Count: > 1 } list)
        {
            var connected = await findConnectedPhoneIds([.. list.Select(item => item.PhoneNumberId)], ct);
            var selectionToken = "sel-" + Guid.NewGuid().ToString("N");
            PendingSelections[selectionToken] = new(input.WabaId, [.. list], input.UserId ?? Guid.Empty, input.OrganizationId,
                input.IsPlatform, input.ExpectedChannelId, input.ExpectedPhoneNumberId, input.ExpectedDisplayNumber);
            return new WhatsAppSignupStartOutcome(null, new WhatsAppNumberSelectionResponse(selectionToken, input.WabaId, WabaName,
                [.. list.Select(item => new WhatsAppNumberSelectionCandidate(item.PhoneNumberId, item.DisplayNumber, item.VerifiedName,
                    connected.Contains(item.PhoneNumberId), QualityRating))]));
        }
        var single = await CompleteSignupAsync(input);
        return single.IsSuccess ? new WhatsAppSignupStartOutcome(single.Value, null) : single.Error;
    }

    public Task<Result<WhatsAppSignupSelection>> FinishSelectionAsync(WhatsAppSignupSelectionInput input, CancellationToken ct) =>
        Task.FromResult(FinishSelection(input));

    private Result<WhatsAppSignupSelection> FinishSelection(WhatsAppSignupSelectionInput input)
    {
        if (Failure is { } failure) return Result.Failure<WhatsAppSignupSelection>(failure);
        // Como el cliente real: el número que se reconecta es el sellado en el paso 1; el pedido no lo puede cambiar.
        if (!PendingSelections.TryGetValue(input.SelectionToken, out var state)
            || state.UserId != input.UserId
            || state.IsPlatform != input.IsPlatform
            || state.OrganizationId != input.OrganizationId
            || (input.ExpectedChannelId is not null && input.ExpectedChannelId != state.ExpectedChannelId))
            return WhatsAppErrors.NumberSelectionInvalid;
        var chosen = state.Candidates.FirstOrDefault(item => item.PhoneNumberId == input.SelectedPhoneNumberId);
        if (string.IsNullOrEmpty(chosen.PhoneNumberId))
            return WhatsAppErrors.NumberSelectionInvalid;
        if (state.ExpectedPhoneNumberId is { } expectedPhoneId && !string.Equals(chosen.PhoneNumberId, expectedPhoneId, StringComparison.Ordinal))
            return WhatsAppErrors.NumberReconnectMismatch(chosen.DisplayNumber, state.ExpectedDisplayNumber ?? expectedPhoneId);
        Interlocked.Increment(ref Signups);
        Subscriptions[state.WabaId] = true;
        return new WhatsAppSignupSelection(new WhatsAppSignupResult(chosen.PhoneNumberId, Token, null,
            PhoneNumber.Create(chosen.DisplayNumber).Value, chosen.VerifiedName ?? VerifiedName, HasPayment, QualityRating, state.WabaId),
            state.ExpectedChannelId);
    }

    public Task<Result<bool>> HasPaymentAsync(string wabaId, string token, CancellationToken ct)
    {
        if (CheckFailure is { } failure) return Task.FromResult(Result.Failure<bool>(failure));
        Assert.Equal(Token, token);
        return Task.FromResult(Result.Success(HasPayment));
    }

    public Task<Result<WhatsAppChannelCheckResult>> CheckChannelAsync(string wabaId, string phoneNumberId, string token, CancellationToken ct)
    {
        if (CheckFailure is { } failure) return Task.FromResult(Result.Failure<WhatsAppChannelCheckResult>(failure));
        Assert.Equal(Token, token);
        return Task.FromResult(Result.Success(new WhatsAppChannelCheckResult(HasPayment, QualityRating)));
    }

    private static PhoneNumber DisplayOf(string phoneNumberId)
    {
        var digits = string.Concat(phoneNumberId.Where(char.IsAsciiDigit));
        if (digits.Length < 8) digits = digits.PadLeft(8, '5');
        return PhoneNumber.Create("+54911" + digits[^8..]).Value;
    }

    private sealed record FakeSelectionState(string WabaId, (string PhoneNumberId, string DisplayNumber, string? VerifiedName)[] Candidates,
        Guid UserId, Guid? OrganizationId, bool IsPlatform, Guid? ExpectedChannelId, string? ExpectedPhoneNumberId, string? ExpectedDisplayNumber);

    public Task<Result> SubscribeAsync(string wabaId, string token, CancellationToken ct)
    {
        Assert.False(string.IsNullOrWhiteSpace(token));
        Subscriptions[wabaId] = true;
        Subscribed.Enqueue(wabaId);
        return Task.FromResult(Result.Success());
    }

    public async Task<Result> UnsubscribeAsync(string wabaId, string token, CancellationToken ct)
    {
        Assert.False(string.IsNullOrWhiteSpace(token));
        if (ThrowOnUnsubscribe) throw new HttpRequestException("Simulated Meta network error");
        if (UnsubscribeFailure is { } failure) return Result.Failure(failure);
        if (BeforeUnsubscribe is { } before) await before(wabaId);
        Subscriptions[wabaId] = false;
        Unsubscribed.Enqueue(wabaId);
        return Result.Success();
    }
}

/// <summary>Las plantillas de Meta simuladas: guarda lo que se mandó y se borró, y lista lo que cada cuenta tiene.</summary>
internal sealed class FakeTemplates : IWhatsAppTemplateClient
{
    private readonly ConcurrentDictionary<string, long> nextByAccount = new(StringComparer.Ordinal);
    public ConcurrentQueue<(string WabaId, WhatsAppTemplateSubmission Submission)> Created { get; } = new();
    public ConcurrentQueue<(string WabaId, string MetaName)> Deleted { get; } = new();
    public ConcurrentDictionary<string, IReadOnlyList<WhatsAppMetaTemplate>> Accounts { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, Error> CreateFailures { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, Error> DeleteFailures { get; } = new(StringComparer.Ordinal);
    public Error? Failure { get; set; }
    /// <summary>El tope de Meta por 24 horas; null, sin tope.</summary>
    public int? MessagingLimit { get; set; }
    public Error? MessagingLimitFailure { get; set; }
    /// <summary>Corre cuando Meta ya creó una plantilla en la cuenta, antes de responder: lo que pasa a la par. Si ahí se corta el
    /// pedido, no hay respuesta, como con el cliente real.</summary>
    public Func<string, Task>? AfterCreate { get; set; }
    /// <summary>Corre cuando el pedido de crear llegó a Meta, antes de que decida qué contestar.</summary>
    public Func<string, Task>? BeforeCreate { get; set; }
    /// <summary>Como <see cref="AfterCreate"/>, cuando Meta ya la borró.</summary>
    public Func<string, Task>? AfterDelete { get; set; }
    /// <summary>Corre mientras Meta arma la lista de la cuenta.</summary>
    public Func<string, Task>? DuringList { get; set; }
    /// <summary>Los tokens que Meta rechaza con 190 al crear, borrar o listar.</summary>
    public ConcurrentDictionary<string, bool> RejectedTokens { get; } = new(StringComparer.Ordinal);

    public Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct) =>
        Task.FromResult(MessagingLimitFailure is { } failure ? Result.Failure<int?>(failure) : Result.Success(MessagingLimit));

    public async Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct)
    {
        Assert.False(string.IsNullOrEmpty(token));
        if (BeforeCreate is { } before) await before(wabaId);
        if (RejectedTokens.ContainsKey(token)) return Result.Failure<WhatsAppMetaTemplate>(WhatsAppErrors.NumberMetaRejected("190"));
        if (CreateFailures.TryGetValue(wabaId, out var accountFailure)) return Result.Failure<WhatsAppMetaTemplate>(accountFailure);
        if (Failure is { } failure) return Result.Failure<WhatsAppMetaTemplate>(failure);
        Created.Enqueue((wabaId, submission));
        if (AfterCreate is { } after) await after(wabaId);
        ct.ThrowIfCancellationRequested();
        return Result.Success(new WhatsAppMetaTemplate(nextByAccount.AddOrUpdate(wabaId, 1, static (_, previous) => previous + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            submission.MetaName, submission.MetaLanguage, WhatsAppTemplateStatus.Pending, submission.Category, null));
    }

    public async Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct)
    {
        Deleted.Enqueue((wabaId, metaName));
        if (RejectedTokens.ContainsKey(token)) return Result.Failure(WhatsAppErrors.NumberMetaRejected("190"));
        if (DeleteFailures.TryGetValue(wabaId, out var accountFailure)) return Result.Failure(accountFailure);
        if (Accounts.TryGetValue(wabaId, out var current))
            Accounts[wabaId] = [.. current.Where(item => item.MetaName != metaName || item.MetaTemplateId != metaTemplateId)];
        if (AfterDelete is { } after) await after(wabaId);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct)
    {
        if (DuringList is { } during) await during(wabaId);
        return RejectedTokens.ContainsKey(token)
            ? Result.Failure<IReadOnlyList<WhatsAppMetaTemplate>>(WhatsAppErrors.NumberMetaRejected("190"))
            : Result.Success(Accounts.TryGetValue(wabaId, out var templates) ? templates : (IReadOnlyList<WhatsAppMetaTemplate>)[]);
    }
}

internal sealed class CapturedLogs : ILoggerProvider
{
    public ConcurrentQueue<string> Entries { get; } = new();
    /// <summary>Lo mismo que <see cref="Entries"/>, con su nivel.</summary>
    public ConcurrentQueue<(LogLevel Level, string Text)> Records { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Logger(this);
    public void Dispose() { }
    private sealed class Logger(CapturedLogs owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (state is IEnumerable<KeyValuePair<string, object?>> fields) text += string.Join(";", fields.Select(value => value.Value?.ToString()));
            owner.Entries.Enqueue(text + exception);
            owner.Records.Enqueue((logLevel, text + exception));
        }
    }
}
