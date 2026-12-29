using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

/// <summary>Binding privado y removible del módulo para el recorrido combinado.</summary>
public static class RecorridoWhatsAppModule
{
    internal const string PlatformToken = "browser-fixture-token";

    // Solo para el host Testing aislado del recorrido. La composición normal y la de adjuntos quedan intactas.
    internal static readonly Predicate<WhatsAppChat> Menu = static _ => true;

    public static void EnableMenu(IServiceCollection services)
    {
        services.RemoveAll<Predicate<WhatsAppChat>>();
        services.AddSingleton(Menu);
    }

    public static void Configure(IWebHostBuilder builder) => builder
        // Program compone la disponibilidad al registrar DI, antes de los callbacks de configuración de WAF.
        .UseSetting("WhatsApp:PhoneNumberId", WhatsAppBrowserControl.NumberId)
        .UseSetting("WhatsApp:AccessToken", PlatformToken)
        .UseSetting("WhatsApp:AppSecret", WhatsAppBrowserControl.AppSecret)
        .UseSetting("WhatsApp:VerifyToken", "browser-fixture-verify")
        .UseSetting("Forms:PublicationWorkerEnabled", "true")
        .UseSetting("Forms:ActionWorkerEnabled", "true")
        .ConfigureAppConfiguration((context, configuration) =>
        {
            if (!context.HostingEnvironment.IsEnvironment("Testing"))
                throw new InvalidOperationException("The private WhatsApp walkthrough requires Testing.");
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:PlatformOwner:Phone"] = WhatsAppBrowserControl.OperatorPhone,
                ["WhatsApp:PhoneNumberId"] = WhatsAppBrowserControl.NumberId,
                ["WhatsApp:AccessToken"] = PlatformToken,
                ["WhatsApp:AppSecret"] = WhatsAppBrowserControl.AppSecret,
                ["WhatsApp:VerifyToken"] = "browser-fixture-verify",
                ["WhatsApp:DisplayPhoneNumber"] = "+5491134567890",
                ["WhatsApp:ProcessInboundInBackground"] = "false",
                ["WhatsApp:DailyAuthCodeLimit"] = "1000",
                ["WhatsApp:ProtectedAuthCodeFraction"] = "0.2",
                ["WhatsApp:DailyNewAuthCodeIpLimit"] = "1000",
                ["Forms:PublicationWorkerEnabled"] = "true",
                ["Forms:ActionWorkerEnabled"] = "true",
            });
        })
        .ConfigureTestServices(services =>
        {
            var senders = services.Where(descriptor => descriptor.ServiceType == typeof(IChannelSender)
                && descriptor.ImplementationType?.FullName?.Contains(".Modules.WhatsApp.", StringComparison.Ordinal) == true).ToArray();
            foreach (var descriptor in senders) services.Remove(descriptor);
            services.AddSingleton<FlowTokenRecordingSender>();
            services.AddSingleton<IChannelSender>(provider => provider.GetRequiredService<FlowTokenRecordingSender>());
            services.AddSingleton<SimulatedAttachmentMenus>();
            services.RemoveAll<Predicate<PrepareWhatsAppFormDocument>>();
            services.AddSingleton<Predicate<PrepareWhatsAppFormDocument>>(provider =>
                provider.GetRequiredService<SimulatedAttachmentMenus>().CanOffer);

            services.RemoveAll<IWhatsAppFlowClient>();
            services.AddSingleton<FakeWhatsAppFlowClient>();
            services.AddSingleton<IWhatsAppFlowClient>(provider => provider.GetRequiredService<FakeWhatsAppFlowClient>());

            services.RemoveAll<IWhatsAppMediaClient>();
            services.AddSingleton<RecorridoWhatsAppMediaClient>();
            services.AddSingleton<IWhatsAppMediaClient>(provider => provider.GetRequiredService<RecorridoWhatsAppMediaClient>());

            // orgProcess drena el webhook. RabbitMQ descarga adjuntos, transcribe y procesa los turnos simulados.
            foreach (var queue in new[] { "whatsapp", WhatsAppModule.TranscriptionQueueName, WhatsAppModule.AssistantQueueName })
            {
                var listenerDescriptor = services.Single(service =>
                    service.ImplementationInstance is QueuedMessageListenerRegistration registration && registration.QueueName == queue);
                var listener = (QueuedMessageListenerRegistration)listenerDescriptor.ImplementationInstance!;
                services[services.IndexOf(listenerDescriptor)] = ServiceDescriptor.Singleton(listener with { IsEnabled = null });
            }
            EnableLostFlowResend(services);
        });

    private static void EnableLostFlowResend(IServiceCollection services)
    {
        // En la cola compartida work todos los interruptores del mensaje deben permitir el consumo.
        // Se mantiene el valor original para los avisos de espera y los demás trabajos.
        for (var index = 0; index < services.Count; index++)
        {
            var descriptor = services[index];
            if (descriptor.ServiceType != typeof(QueuedMessageCopySwitch) || descriptor.IsKeyedService
                || descriptor.ImplementationFactory is not { } create)
                continue;

            services[index] = ServiceDescriptor.Describe(descriptor.ServiceType, provider =>
            {
                var entry = (QueuedMessageCopySwitch)create(provider);
                return entry.MessageType == typeof(ResendLostFlowReply) ? entry with { ConsumesHere = true } : entry;
            }, descriptor.Lifetime);
        }
    }
}

/// <summary>Solo las organizaciones de la prueba de adjuntos pueden emitir listas en el host con transporte simulado.</summary>
internal sealed class SimulatedAttachmentMenus
{
    private readonly ConcurrentDictionary<Guid, byte> _organizations = new();

    internal void Enable(Guid tenantId) => _organizations.TryAdd(tenantId, 0);

    internal bool CanOffer(PrepareWhatsAppFormDocument message) =>
        message.TenantId is { } id && _organizations.ContainsKey(id);
}

/// <summary>
/// Cliente simulado de Graph Flows para el entorno aislado del recorrido (E14, B12): publica al primer intento verificando el
/// SHA-256 del <c>flow.json</c> subido y entrega una URL de vista previa oficial limpia sobre <c>business.facebook.com</c>.
/// </summary>
public sealed class FakeWhatsAppFlowClient : IWhatsAppFlowClient
{
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, SimulatedFlow> _flows = new(StringComparer.Ordinal);

    public FakeWhatsAppFlowClient(IHostEnvironment environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("Simulated WhatsApp Flows require Testing.");
        _clock = clock;
    }

    public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(wabaId) || string.IsNullOrWhiteSpace(token))
            return Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, WhatsAppErrors.FlowAccountUnavailableCode));

        return Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));
    }

    public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(wabaId) || string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(flowName))
            return Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: WhatsAppErrors.FlowProviderRejectedCode));

        var metaFlowId = "flow-sim-" + Guid.NewGuid().ToString("N")[..16];
        _flows[metaFlowId] = new SimulatedFlow(wabaId, flowName, AssetSha256: null, Published: false);
        return Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, metaFlowId));
    }

    public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(metaFlowId) || string.IsNullOrWhiteSpace(token)
            || flowJsonUtf8 is not { Length: > 0 } || !_flows.TryGetValue(metaFlowId, out var existing))
        {
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, [], WhatsAppErrors.FlowProviderRejectedCode));
        }

        try
        {
            using var _ = JsonDocument.Parse(flowJsonUtf8);
        }
        catch (JsonException)
        {
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.ValidationFailed, [], WhatsAppErrors.FlowValidationFailedCode));
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
        _flows[metaFlowId] = existing with { AssetSha256 = sha256 };
        return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
    }

    public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(metaFlowId) || string.IsNullOrWhiteSpace(token)
            || !_flows.TryGetValue(metaFlowId, out var existing) || existing.AssetSha256 is null)
        {
            return Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, [], WhatsAppErrors.FlowProviderRejectedCode));
        }

        _flows[metaFlowId] = existing with { Published = true };
        return Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Success, []));
    }

    public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(wabaId) || string.IsNullOrWhiteSpace(metaFlowId) || string.IsNullOrWhiteSpace(token)
            || !_flows.TryGetValue(metaFlowId, out var existing) || !string.Equals(existing.WabaId, wabaId, StringComparison.Ordinal))
        {
            return Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: WhatsAppErrors.FlowProviderRejectedCode));
        }

        var status = existing.Published ? WhatsAppFlowRemoteStatus.Published : WhatsAppFlowRemoteStatus.Draft;
        return Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, status, existing.AssetSha256));
    }

    public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(metaFlowId) || string.IsNullOrWhiteSpace(token)
            || !_flows.TryGetValue(metaFlowId, out var existing) || existing.AssetSha256 is null)
        {
            return Task.FromResult(new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: WhatsAppErrors.FlowPreviewUnavailableCode));
        }

        var url = $"https://business.facebook.com/wa/manage/flows/{Uri.EscapeDataString(metaFlowId)}/preview/";
        var expiresAtUtc = _clock.GetUtcNow().UtcDateTime.AddHours(1);
        return Task.FromResult(new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Success, url, expiresAtUtc));
    }

    public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var check = Inspect(wabaId, metaFlowId, flowName, token);
        if (check == WhatsAppFlowDeprecationCheck.Published)
        {
            _flows[metaFlowId] = _flows[metaFlowId] with { Deprecated = true };
        }

        return Task.FromResult(check is WhatsAppFlowDeprecationCheck.Published or WhatsAppFlowDeprecationCheck.Deprecated
            or WhatsAppFlowDeprecationCheck.Missing
            ? WhatsAppFlowDeprecationOutcome.Deprecated
            : WhatsAppFlowDeprecationOutcome.Rejected);
    }

    public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Inspect(wabaId, metaFlowId, flowName, token));
    }

    private WhatsAppFlowDeprecationCheck Inspect(string wabaId, string metaFlowId, string flowName, string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return WhatsAppFlowDeprecationCheck.NoAccess;
        if (!_flows.TryGetValue(metaFlowId, out var existing)) return WhatsAppFlowDeprecationCheck.Missing;
        if (!string.Equals(existing.WabaId, wabaId, StringComparison.Ordinal)
            || !string.Equals(existing.FlowName, flowName, StringComparison.Ordinal))
        {
            return WhatsAppFlowDeprecationCheck.Mismatch;
        }

        if (existing.Deprecated) return WhatsAppFlowDeprecationCheck.Deprecated;
        return existing.Published ? WhatsAppFlowDeprecationCheck.Published : WhatsAppFlowDeprecationCheck.Draft;
    }

    private sealed record SimulatedFlow(string WabaId, string FlowName, string? AssetSha256, bool Published, bool Deprecated = false)
    {
        public override string ToString() => nameof(SimulatedFlow);
    }
}

/// <summary>
/// Transporte WhatsApp simulado para el recorrido aislado (E14, B12): jamás sale a Meta, rechaza cargas inválidas como
/// <c>ForbiddenWhatsAppSender</c> y guarda en memoria el <c>flow_token</c> emitido por número y destinatario.
/// </summary>
public sealed class FlowTokenRecordingSender : IChannelReceiptSender
{
    private readonly TimeProvider _clock;
    private readonly Lock _sync = new();
    private readonly Dictionary<(string PhoneNumberId, string To), List<RecordedFlow>> _flows = new();

    public FlowTokenRecordingSender(IHostEnvironment environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("WhatsApp Flow token recorder requires Testing.");
        _clock = clock;
    }

    public string Key => "whatsapp";

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WhatsAppOutboundMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload);
            message?.Validate();
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            message = null;
        }

        if (message is null)
        {
            return Task.FromResult(OutboxDeliveryReceipt.Rejected(WhatsAppSendFailures.Rejected, retryable: false));
        }

        if (message.Flow is { } flow)
        {
            var recorded = new RecordedFlow(
                message.PhoneNumberId,
                message.To,
                message.Body!,
                flow.FlowId,
                flow.FlowName,
                flow.FlowToken,
                flow.FlowCta,
                flow.Screen,
                flow.DataJson,
                _clock.GetUtcNow().UtcDateTime);

            lock (_sync)
            {
                var key = (message.PhoneNumberId, message.To);
                if (!_flows.TryGetValue(key, out var list))
                {
                    list = [];
                    _flows[key] = list;
                }

                list.Add(recorded);
            }
        }

        var wamid = "wamid.fixture.out." + Guid.NewGuid().ToString("N");
        return Task.FromResult(OutboxDeliveryReceipt.Accepted(wamid, message.PhoneNumberId, message.Kind.ToString()));
    }

    public async Task SendAsync(string payload, CancellationToken cancellationToken)
    {
        var receipt = await SendWithReceiptAsync(payload, cancellationToken);
        if (!receipt.IsAccepted)
        {
            throw new InvalidOperationException("WhatsApp transport is forbidden for invalid isolated payloads.");
        }
    }

    internal IReadOnlyList<RecordedFlow> ListFlows(string phoneNumberId, string to, DateTime sinceUtc)
    {
        lock (_sync)
        {
            return _flows.TryGetValue((phoneNumberId, to), out var list)
                ? [.. list.Where(item => item.RecordedAtUtc >= sinceUtc)]
                : [];
        }
    }

    internal sealed record RecordedFlow(
        string PhoneNumberId,
        string To,
        string Body,
        string? FlowId,
        string? FlowName,
        string FlowToken,
        string FlowCta,
        string Screen,
        string? DataJson,
        DateTime RecordedAtUtc)
    {
        public override string ToString() => nameof(RecordedFlow);
    }
}
