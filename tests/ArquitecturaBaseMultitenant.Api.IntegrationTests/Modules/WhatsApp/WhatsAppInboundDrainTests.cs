using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B15 (KAN-423, ADR 0076): comprueba que el webhook encole <see cref="DrainWhatsAppInbound"/> dentro de su unidad de trabajo
/// y procese la entrada en menos de 1 s por <c>LISTEN/NOTIFY</c>, que dos drenajes simultáneos procesen cada fila exactamente
/// una vez, que con <c>ProcessInboundInBackground=false</c> el consumidor no drene y que el corte reencole la señal.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppInboundDrainTests(ApiFactory factory)
{
    internal const string Secret = "drain-webhook-fixture-secret";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan SignalBound = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Webhook_message_is_processed_by_the_transactional_drain_signal_long_before_the_poll()
    {
        var phoneNumberId = "drain-fast-" + Guid.NewGuid().ToString("N")[..12];
        var consumer = new NotifyingInboundConsumer(phoneNumberId);

        WebApplicationFactory<Program> Copy(bool consumeHere) => factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", phoneNumberId);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:AppSecret", Secret);
            builder.UseSetting("WhatsApp:VerifyToken", "drain-fixture-verify");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", consumeHere ? "true" : "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppInboundConsumer>();
                if (consumeHere) services.AddScoped<IWhatsAppInboundConsumer>(_ => consumer);
            });
        });
        // La copia que devuelve el 200 a Meta no consume. La otra ya está escuchando cuando llega el webhook.
        await using var host = Copy(consumeHere: true);
        using var listener = host.CreateClient();
        await using var producer = Copy(consumeHere: false);
        using var client = producer.CreateClient();

        // Calienta LISTEN/NOTIFY y la suscripción de RabbitMQ antes de medir.
        var warmupWamid = "wamid.warmup." + Guid.NewGuid().ToString("N");
        var warmupWaiter = consumer.WaitForAsync(warmupWamid);
        using (var warmup = await PostSignedWebhookAsync(client, phoneNumberId, "+5491140000001", warmupWamid, "Calentamiento"))
        {
            Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
        }

        await warmupWaiter.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        var measuredWamid = "wamid.fast." + Guid.NewGuid().ToString("N");
        var measuredWaiter = consumer.WaitForAsync(measuredWamid);
        var stopwatch = Stopwatch.StartNew();

        using (var response = await PostSignedWebhookAsync(client, phoneNumberId, "+5491140000002", measuredWamid, "Mensaje medido"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Lo que se prueba es que entra por la señal y no por la consulta de respaldo (30 s). Localmente tarda menos de 1 s;
        // el tope de 5 s deja margen a un runner cargado del CI, donde 1 s fallaba sin que la señal faltara (13/12).
        await measuredWaiter.WaitAsync(SignalBound, Ct);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < SignalBound,
            $"La entrada del webhook tardó {stopwatch.Elapsed.TotalMilliseconds:F0} ms; por la señal debía procesarse en menos de {SignalBound.TotalSeconds:F0} s.");

        // El consumidor avisa antes de que el drenaje confirme la marca de procesado: se espera la marca, con el mismo tope.
        var processedBy = Stopwatch.StartNew();
        DateTime? processedAtUtc;
        do
        {
            await using var verify = host.Services.CreateAsyncScope();
            processedAtUtc = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<WhatsAppMessage>()
                .AsNoTracking()
                .Where(message => message.PhoneNumberId == phoneNumberId && message.Wamid == measuredWamid)
                .Select(message => message.ProcessedAtUtc)
                .SingleAsync(Ct);
            if (processedAtUtc is null) await Task.Delay(50, Ct);
        }
        while (processedAtUtc is null && processedBy.Elapsed < SignalBound);

        Assert.NotNull(processedAtUtc);
    }

    [Fact]
    public async Task Two_concurrent_drains_process_each_row_once_and_disabled_background_or_cutoff_behave_as_declared()
    {
        var phoneNumberId = "drain-conc-" + Guid.NewGuid().ToString("N")[..12];
        var consumer = new CountingInboundConsumer(phoneNumberId);
        var recordingQueue = new RecordingDrainQueue();

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", phoneNumberId);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer>(_ => consumer);
                services.RemoveAll<IMessageQueue>();
                services.AddScoped<IMessageQueue>(_ => recordingQueue);
            });
        });
        using var _ = host.CreateClient();

        // 1) Con ProcessInboundInBackground=false, el consumidor de DrainWhatsAppInbound no procesa la fila pendiente.
        var disabledId = await SeedInboundAsync(host.Services, phoneNumberId, "+5491141000099");
        await using (var disabledScope = host.Services.CreateAsyncScope())
        {
            var result = await disabledScope.ServiceProvider.GetRequiredService<IWhatsAppInboundDrainService>()
                .ConsumeAsync(new DrainWhatsAppInbound(), Ct);
            Assert.True(result.IsSuccess);
        }

        Assert.False(consumer.Counts.ContainsKey(disabledId));
        Assert.Equal(1, await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct));
        Assert.Equal(1, consumer.Counts[disabledId]);

        // 2) Dos drenajes simultáneos sobre 12 filas pendientes procesan cada fila exactamente una vez.
        var seededIds = new Guid[12];
        for (var i = 0; i < seededIds.Length; i++)
        {
            seededIds[i] = await SeedInboundAsync(host.Services, phoneNumberId, $"+54911410001{i:D2}");
        }

        var drainA = CreateReplicaDrain(host.Services, phoneNumberId);
        var drainB = CreateReplicaDrain(host.Services, phoneNumberId);
        var confirmed = await Task.WhenAll(DrainAsync(drainA), DrainAsync(drainB));
        // La copia que termina mientras la otra está reservando la última fila devuelve su señal, y el transporte se la vuelve
        // a entregar. Con las dos quietas ya no queda nada: la reentrega no repite ninguna fila.
        if (!confirmed[0]) await drainA.DrainAsync(Ct);
        if (!confirmed[1]) await drainB.DrainAsync(Ct);

        foreach (var id in seededIds)
        {
            Assert.Equal(1, consumer.Counts[id]);
        }

        await using (var verify = host.Services.CreateAsyncScope())
        {
            var remaining = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<WhatsAppMessage>()
                .AsNoTracking()
                .CountAsync(message => seededIds.Contains(message.Id) && message.ProcessedAtUtc == null, Ct);
            Assert.Equal(0, remaining);
        }

        // 3) Corte a los 30 s: si corta con trabajo procesado, reencola DrainWhatsAppInbound.
        var cutoffFirst = await SeedInboundAsync(host.Services, phoneNumberId, "+5491141000201");
        var cutoffSecond = await SeedInboundAsync(host.Services, phoneNumberId, "+5491141000202");
        var signalsBefore = recordingQueue.Signals;

        await drainA.DrainWithCutoffAsync(TimeSpan.Zero, Ct);

        Assert.Equal(signalsBefore + 1, recordingQueue.Signals);
        Assert.Equal(1, consumer.Counts.GetValueOrDefault(cutoffFirst) + consumer.Counts.GetValueOrDefault(cutoffSecond));
    }

    [Fact]
    public async Task Startup_and_redelivery_wake_an_interrupted_reservation_at_expiry_and_stop_when_idle()
    {
        var phoneNumberId = "drain-rescue-" + Guid.NewGuid().ToString("N")[..12];
        var clock = new FakeTimeProvider(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var consumer = new CountingInboundConsumer(phoneNumberId);
        var recordingQueue = new RecordingDrainQueue();

        // Una señal de otra prueba puede reclamar cualquier entrada o reprogramar su reserva.
        // La base y el vhost son propios. Las pasadas del rescate se disparan a mano con el reloj de la prueba.
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await using var host = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", phoneNumberId);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "true");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer>(_ => consumer);
                services.RemoveAll<IMessageQueue>();
                services.AddScoped<IMessageQueue>(_ => recordingQueue);
            });
        });
        using var _ = host.CreateClient();

        var safetyParticipant = ActivatorUtilities.CreateInstance<WhatsAppInboundSafetyNetParticipant>(host.Services);

        // En reposo (sin filas reclamables a esta hora): 0 señales.
        await safetyParticipant.RunAsync(startedAtUtc: null, Ct);
        Assert.Equal(0, recordingQueue.Signals);

        // Una reserva vigente necesita un aviso para su vencimiento si se interrumpió la copia anterior.
        var seededId = await SeedInboundAsync(host.Services, phoneNumberId, "+5491141000301");
        await using (var claimScope = host.Services.CreateAsyncScope())
        {
            var claimed = await claimScope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ClaimAsync(Ct);
            Assert.True(claimed.IsSuccess);
            Assert.Equal(seededId, claimed.Value?.MessageId);
        }

        clock.Advance(TimeSpan.FromSeconds(30));
        var passive = ActivatorUtilities.CreateInstance<WhatsAppInboundSafetyNetParticipant>(host.Services,
            Microsoft.Extensions.Options.Options.Create(new WhatsAppOptions { ProcessInboundInBackground = false }));
        await passive.RunAsync(startedAtUtc: null, Ct);
        Assert.Equal(0, recordingQueue.Signals);
        await passive.RunAsync(clock.GetUtcNow().UtcDateTime, Ct);
        Assert.Equal(1, recordingQueue.Signals);
        Assert.True(recordingQueue.LastDelay > TimeSpan.Zero);

        // Si la red entrega la última señal antes de que expire la reserva, queda una continuación para esa fecha.
        await host.Services.GetRequiredService<IWhatsAppInboundDrain>().DrainAsync(Ct);
        Assert.Equal(2, recordingQueue.Signals);
        Assert.True(recordingQueue.LastDelay > TimeSpan.Zero);

        // Lease vencido: el aviso de respaldo al arrancar tampoco repite la entrada.
        clock.Advance(TimeSpan.FromMinutes(3));
        await safetyParticipant.RunAsync(startedAtUtc: null, Ct);
        Assert.Equal(3, recordingQueue.Signals);

        Assert.Equal(1, await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct));
        Assert.Equal(1, consumer.Counts[seededId]);

        await safetyParticipant.RunAsync(startedAtUtc: null, Ct);
        Assert.Equal(3, recordingQueue.Signals);
    }

    [Fact]
    public async Task A_locked_last_input_or_key_change_cannot_acknowledge_the_only_signal()
    {
        var number = "drain-blocked-" + Guid.NewGuid().ToString("N")[..12];
        var consumer = new CountingInboundConsumer(number);
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await using var host = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", number);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer>(_ => consumer);
            });
        });
        var id = await SeedInboundAsync(host.Services, number, "+5491141000310");
        var unavailable = new WhatsAppInboundDrain(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new WhatsAppOptions { PhoneNumberId = number, ProcessInboundInBackground = true }),
            [new UnavailableKeys()], host.Services.GetRequiredService<TimeProvider>(), NullLogger<WhatsAppInboundDrain>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unavailable.DrainAsync(Ct));

        var drain = CreateReplicaDrain(host.Services, number);
        await using (var connection = new Npgsql.NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var transaction = await connection.BeginTransactionAsync(Ct);
            await using var command = new Npgsql.NpgsqlCommand(
                """SELECT "Id" FROM identity."WhatsAppMessages" WHERE "Id"=$1 FOR UPDATE""", connection, transaction);
            command.Parameters.AddWithValue(id);
            Assert.Equal(id, await command.ExecuteScalarAsync(Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => drain.DrainAsync(Ct));
            Assert.Empty(consumer.Counts);
            await transaction.RollbackAsync(Ct);
        }
        await drain.DrainAsync(Ct);
        await drain.DrainAsync(Ct);
        Assert.Equal(1, consumer.Counts[id]);
    }

    private sealed class UnavailableKeys : IKeyRingReadiness
    {
        public Task<bool> MatchesAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    }

    /// <summary>
    /// Drena una vez, como cuando llega la señal: <c>false</c> si la copia la devolvió porque quedaba una fila tomada por otra
    /// (<see cref="A_locked_last_input_or_key_change_cannot_acknowledge_the_only_signal"/>).
    /// </summary>
    private static async Task<bool> DrainAsync(WhatsAppInboundDrain drain)
    {
        try
        {
            await drain.DrainAsync(Ct);
            return true;
        }
        catch (InvalidOperationException error) when (error.Message == "WhatsApp inbound work is still locked.")
        {
            return false;
        }
    }

    private static WhatsAppInboundDrain CreateReplicaDrain(IServiceProvider services, string phoneNumberId) =>
        new(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new WhatsAppOptions { PhoneNumberId = phoneNumberId, ProcessInboundInBackground = true }),
            services.GetServices<IKeyRingReadiness>(),
            services.GetRequiredService<TimeProvider>(),
            NullLogger<WhatsAppInboundDrain>.Instance);

    private static async Task<Guid> SeedInboundAsync(IServiceProvider services, string phoneNumberId, string phone)
    {
        var id = Guid.Empty;
        await using var scope = services.CreateAsyncScope();
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var waId = PhoneNumber.Create(phone).Value;
            var contact = await db.Set<WhatsAppContact>().SingleOrDefaultAsync(row => row.WaId == waId.Value, ct);
            if (contact is null)
            {
                contact = WhatsAppContact.Create(waId, nowUtc);
                db.Set<WhatsAppContact>().Add(contact);
            }

            var message = WhatsAppMessage.Create(
                phoneNumberId,
                "wamid.seed." + Guid.NewGuid().ToString("N"),
                WhatsAppMessage.InboundEventType,
                WhatsAppMessageDirection.Inbound,
                WhatsAppMessageKind.Text,
                WhatsAppMessageStatus.Pending,
                nowUtc,
                nowUtc,
                contact.Id);
            db.Set<WhatsAppMessage>().Add(message);
            id = message.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return id;
    }

    internal static Task<HttpResponseMessage> PostSignedWebhookAsync(
        HttpClient client,
        string phoneNumberId,
        string from,
        string wamid,
        string bodyText)
    {
        var payload = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = "waba-" + phoneNumberId,
                    changes = new[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                                messages = new[]
                                {
                                    new
                                    {
                                        from = from.TrimStart('+'),
                                        id = wamid,
                                        type = "text",
                                        text = new { body = bodyText },
                                        timestamp = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds()
                                            .ToString(System.Globalization.CultureInfo.InvariantCulture),
                                    },
                                },
                            },
                        },
                    },
                },
            },
        });

        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(payload));
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(hash));
        return client.SendAsync(request, Ct);
    }

    private sealed class NotifyingInboundConsumer(string expectedPhoneNumberId) : IWhatsAppInboundConsumer
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> waiters = new(StringComparer.Ordinal);

        public Task WaitForAsync(string wamid) =>
            waiters.GetOrAdd(wamid, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
        {
            if (string.Equals(context.Message.PhoneNumberId, expectedPhoneNumberId, StringComparison.Ordinal))
            {
                waiters.GetOrAdd(context.Message.Wamid, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
                    .TrySetResult();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class CountingInboundConsumer(string expectedPhoneNumberId) : IWhatsAppInboundConsumer
    {
        public ConcurrentDictionary<Guid, int> Counts { get; } = new();

        public async Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
        {
            if (!string.Equals(context.Message.PhoneNumberId, expectedPhoneNumberId, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(15, ct);
            Counts.AddOrUpdate(context.Message.Id, 1, static (_, current) => current + 1);
        }
    }

    private sealed class RecordingDrainQueue : IMessageQueue
    {
        private int signals;

        public int Signals => Volatile.Read(ref signals);
        public TimeSpan? LastDelay { get; private set; }

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            if (message is DrainWhatsAppInbound)
            {
                Interlocked.Increment(ref signals);
            }

            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            LastDelay = delay;
            return SendAsync(message, cancellationToken);
        }
    }
}
