using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Una base con RabbitMQ real y ningún trabajo por reloj: el retiro que nadie despierta con una señal queda pendiente. Forms dice qué
/// versiones ya no se usan y Meta cuenta cada pedido. El tiempo pasa con <see cref="AdvanceAsync"/>, que corre las fechas hacia atrás.
/// </summary>
internal sealed class FlowRetirementWorld : IAsyncDisposable
{
    // Uno detrás de otro: al azar, entre mil personas dos pueden recibir el mismo número.
    private static int s_lastPhone = RandomNumberGenerator.GetInt32(30_000_000, 59_000_000);

    internal const string Contract = "whatsapp.check-flow-deprecation";
    internal const string Token = "token-retiro";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly ApiFactory _factory = new() { BackgroundJobs = false };
    private readonly List<WebApplicationFactory<Program>> _hosts = [];
    private HttpClient? _operator;
    private DateTime _lostUntil = DateTime.UnixEpoch;
    private bool _consumes;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WhatsAppFlowDeprecationTests.FakeFormSource Forms { get; } = new();
    public WhatsAppFlowDeprecationTests.FakeFlowClient Meta { get; } = new();
    public RecordSink Records { get; } = new();
    public WebApplicationFactory<Program> Host { get; private set; } = null!;

    internal sealed record ConnectedOrganization(Guid Id, Guid OwnerId, WhatsAppChannel Channel);

    /// <summary>Un formulario mandado a un cliente, con el token que vuelve en su respuesta.</summary>
    internal sealed record Send(Guid SessionId, PhoneNumber Phone, string FlowToken, DateTime ExpiresAtUtc);

    /// <summary>Una señal que todavía no se terminó, con la hora en que sale; null si es enseguida.</summary>
    internal sealed record Signal(CheckWhatsAppFlowDeprecation Message, DateTime? DeliveryAtUtc);

    /// <summary>Formularios de verdad en vez de <see cref="Forms"/> y <see cref="Records"/>: publica, da de baja y borra por sus rutas.</summary>
    private bool RealForms { get; init; }

    public static async Task<FlowRetirementWorld> StartAsync(bool transport = true, Action<IWebHostBuilder>? configure = null, bool realForms = false)
    {
        var world = new FlowRetirementWorld { RealForms = realForms };
        await world._factory.InitializeAsync();
        world.Host = world.NewHost(transport, configure);
        return world;
    }

    /// <summary>
    /// Otra copia de la Api sobre la misma base y el mismo RabbitMQ. Sin transporte guarda sus señales y no publica ni consume, como una
    /// copia que se cae justo después de confirmar.
    /// </summary>
    public WebApplicationFactory<Program> NewHost(bool transport = true, Action<IWebHostBuilder>? configure = null)
    {
        _consumes |= transport;
        var host = WhatsAppAttentionJourney.Host(_factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:ProcessInboundInBackground"] = "true",
        }).WithFakeCloud().WithWebHostBuilder(builder =>
        {
            if (!transport) builder.UseSetting("FileDispatch:Enabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppFlowClient>();
                services.AddSingleton<IWhatsAppFlowClient>(Meta);
                if (RealForms) return;
                services.RemoveAll<IStructuredFormSource>();
                services.AddSingleton<IStructuredFormSource>(Forms);
                services.RemoveAll<IStructuredRecordSink>();
                services.AddSingleton<IStructuredRecordSink>(Records);
            });
            configure?.Invoke(builder);
        });
        _hosts.Add(host);
        return host;
    }

    /// <summary>Arranca la copia: desde acá publica lo que haya en la base y consume.</summary>
    public static async Task RunAsync(WebApplicationFactory<Program> host)
    {
        using var client = host.CreateClient();
        using var health = await client.GetAsync("/health", Ct);
        Assert.True(health.IsSuccessStatusCode);
    }

    /// <summary>Lo que corre cada copia al arrancar fuera de las pruebas, con los demás participantes.</summary>
    public static async Task RecoverAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>()
            .ExecuteAsync(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, Ct);
    }

    public static DateTime UtcNow => TimeProvider.System.GetUtcNow().UtcDateTime;

    /// <summary>Una organización con WhatsApp prendido y un número conectado.</summary>
    public async Task<ConnectedOrganization> OrganizationAsync(string name = "Retiro")
    {
        var ownerId = Guid.Empty;
        await SaveAsync(null, async (services, ct) => ownerId = (await services.GetRequiredService<IUserRepository>()
            .CreateAsync("Dueña del retiro", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id);
        var owner = new AccountJourney(ownerId, Email.Create($"retiro-{Guid.NewGuid():N}@example.test").Value);
        var id = await OrganizationJourney.StageAsync(Host, owner, $"{name} {Guid.NewGuid().ToString("N")[..6]}", Ct);
        await WhatsAppAttentionJourney.EnableAsync(Host, id, Ct);

        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(id, null, phoneId, "waba-" + phoneId, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Retiro", false, true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", UtcNow.AddDays(-1));
        await SaveAsync(null, (services, _) =>
        {
            channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, Token), null);
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, id, "Número de prueba del retiro", UtcNow));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        });
        return new ConnectedOrganization(id, ownerId, channel);
    }

    /// <summary>Un Flow de una versión de ese formulario, que ya no se usa salvo que se diga lo contrario.</summary>
    public async Task<WhatsAppFlowBinding> FlowAsync(ConnectedOrganization organization, Guid formId, bool retired = true, bool published = true,
        Action<WhatsAppFlowBinding>? prepare = null) =>
        (await FlowsAsync(organization, formId, 1, retired, published, prepare)).Single();

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> FlowsAsync(ConnectedOrganization organization, Guid formId, int count, bool retired = true,
        bool published = true, Action<WhatsAppFlowBinding>? prepare = null)
    {
        WhatsAppFlowBinding[] bindings = [.. Enumerable.Range(0, count).Select(index =>
        {
            // Un Flow sin preguntas: su respuesta trae solo el token del envío.
            var binding = WhatsAppFlowDeprecationTests.PublishedBinding(organization.Channel.WabaId, $"99{index:000}", UtcNow, publish: published,
                fieldMap: JsonSerializer.Serialize(new WhatsAppFlowFieldMap(WhatsAppFlowLimits.Profile, [])));
            prepare?.Invoke(binding);
            return binding;
        })];
        await SaveAsync(organization.Id, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(bindings);
            return Task.CompletedTask;
        });
        Guid[] versions = [.. bindings.Select(binding => binding.VersionId)];
        Forms.Versions.AddOrUpdate(formId, versions, (_, known) => [.. known, .. versions]);
        if (retired) Forms.Retired.UnionWith(versions);
        return bindings;
    }

    /// <summary>El formulario mandado a un cliente nuevo, que vence en <paramref name="expiresIn"/>.</summary>
    public async Task<Send> SendAsync(ConnectedOrganization organization, WhatsAppFlowBinding binding, TimeSpan expiresIn)
    {
        Send? sent = null;
        await SaveAsync(organization.Id, (services, _) =>
        {
            (sent, var rows) = NewSend(services, organization, binding, UtcNow.Add(expiresIn));
            services.GetRequiredService<ApplicationDbContext>().AddRange(rows);
            return Task.CompletedTask;
        });
        return sent!;
    }

    /// <summary>Las filas de un envío, sin guardar.</summary>
    public static (Send Send, object[] Rows) NewSend(IServiceProvider services, ConnectedOrganization organization, WhatsAppFlowBinding binding, DateTime expiresAtUtc)
    {
        var phone = PhoneNumber.Create("+54911" + Interlocked.Increment(ref s_lastPhone).ToString(CultureInfo.InvariantCulture)).Value;
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var sentAtUtc = expiresAtUtc.AddHours(-3);
        var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
        var chat = WhatsAppChat.ForCustomer(organization.Channel.Id, phone, customer.Id, sentAtUtc);
        var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, organization.OwnerId, binding.VersionId, 1, binding.Id,
            "Visita", "es-AR", services.GetRequiredService<ISecureTokenGenerator>().Hash(token), sentAtUtc, expiresAtUtc, null, null);
        return (new Send(session.Id, phone, token, expiresAtUtc), [customer, chat, session]);
    }

    /// <summary>
    /// La respuesta de ese cliente ya llegó y espera en la cola de entrada, sin nadie que la procese hasta <see cref="SettleRepliesAsync"/>.
    /// Con <paramref name="readable"/> trae el token de su envío; si no, no se puede abrir y nadie sabe a cuál contesta.
    /// </summary>
    public async Task<Guid> ReplyAsync(ConnectedOrganization organization, Send send, bool readable = true, Guid? accountId = null)
    {
        var occurredAtUtc = UtcNow.AddSeconds(-1);
        var messageId = Guid.Empty;
        await SaveAsync(null, (services, _) =>
        {
            var protector = services.GetRequiredService<IPayloadProtector>();
            var contact = WhatsAppContact.Create(send.Phone, occurredAtUtc);
            var message = WhatsAppMessage.Create(organization.Channel.PhoneNumberId, "wamid.retiro." + Guid.NewGuid().ToString("N"),
                WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Interactive, WhatsAppMessageStatus.Pending,
                occurredAtUtc, occurredAtUtc, contact.Id, originalUserId: accountId, channelId: organization.Channel.Id,
                protectedFlowResponse: readable
                    ? protector.Protect(JsonSerializer.Serialize(new { flow_token = send.FlowToken }), organization.Id) : "no-se-puede-abrir");
            services.GetRequiredService<ApplicationDbContext>().AddRange(contact, message);
            messageId = message.Id;
            return Task.CompletedTask;
        });
        return messageId;
    }

    /// <summary>Procesa la cola de entrada, como la señal que deja el webhook.</summary>
    public Task SettleRepliesAsync() => SaveAsync(null, (services, ct) =>
        services.GetRequiredService<IMessageQueue>().SendAsync(new DrainWhatsAppInbound(), ct));

    /// <summary>Un cambio en ese formulario: Forms le pide al canal que lo mire, en su propia transacción.</summary>
    public Task ChangeFormAsync(ConnectedOrganization organization, Guid formId) => SaveAsync(organization.Id, (services, ct) =>
        services.GetRequiredService<IStructuredFormChannel>().ScheduleRetirementCheckAsync(formId, ct));

    /// <summary>Un operador prende o apaga WhatsApp en la organización desde Plataforma.</summary>
    public async Task SetModuleAsync(ConnectedOrganization organization, bool enabled)
    {
        if (_operator is null)
        {
            _operator = Host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            var account = await AccountJourney.RegisterAsync(Host, _operator, Ct);
            await PlatformOperators.GrantAsync(Host.Services, account.UserId, PlatformOperators.All, Ct);
            await AccountJourney.AuthorizeAsync(_operator, "platform", Ct);
        }

        var path = $"/api/platform/tenants/{organization.Id}/features";
        var version = (await _operator.GetFromJsonAsync<JsonElement>(path, Ct)).EnumerateArray()
            .Single(row => row.GetProperty("key").GetString() == WhatsAppFeature.Key).GetProperty("version").GetUInt32();
        using var saved = await _operator.PutAsJsonAsync($"{path}/{WhatsAppFeature.Key}",
            new { enabled, source = "Manual", version, reason = "Prueba del retiro de formularios" }, Ct);
        await SavedVersion.ReadAsync(saved, Ct);
    }

    public async Task<WhatsAppFlowBinding> ReadAsync(WhatsAppFlowBinding binding)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(binding.TenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().AsNoTracking()
            .SingleAsync(row => row.Id == binding.Id, Ct);
    }

    /// <summary>Entrega una señal a esa copia, en el alcance de su organización o en el de Plataforma, como el transporte.</summary>
    public static async Task ConsumeAsync(WebApplicationFactory<Program> host, CheckWhatsAppFlowDeprecation message)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var organization = message.TenantId is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        var consumed = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<CheckWhatsAppFlowDeprecation>>()
            .ConsumeAsync(message, Ct);
        Assert.True(consumed.IsSuccess, consumed.IsFailure ? consumed.Error.Code : null);
    }

    /// <summary>Un envío en curso: tiene tomado el vínculo hasta que se suelta la conexión.</summary>
    public async Task<NpgsqlConnection> HoldAsync(WhatsAppFlowBinding binding)
    {
        var connection = await ConnectAsync();
        await using var hold = new NpgsqlCommand($"""
            BEGIN; SELECT 1 FROM tenant."WhatsAppFlowBindings" WHERE "Id" = '{binding.Id}' FOR SHARE
            """, connection);
        await hold.ExecuteNonQueryAsync(Ct);
        return connection;
    }

    /// <summary>Marcado para retirar y esperando hasta esa hora, con una sola señal que sale entonces.</summary>
    public async Task AssertWaitsUntilAsync(WhatsAppFlowBinding binding, DateTime dueUtc)
    {
        Assert.True(await TryUntilAsync(async () =>
        {
            var stored = await ReadAsync(binding);
            return stored.DeprecationState is WhatsAppFlowDeprecationState.Pending or WhatsAppFlowDeprecationState.Uncertain
                && !stored.DeprecationInFlight && stored.DeprecationNextCheckAtUtc is { } next && Same(next, dueUtc);
        }), "The flow is not waiting for that date.");
        await QuietAsync();
        var signal = Assert.Single(await SignalsAsync(), signal => signal.Message.DueUtc is { } due && Same(due, dueUtc));
        Assert.Equal((binding.TenantId, WhatsAppFlowDeprecationSignal.Due), (signal.Message.TenantId, signal.Message.Kind));
        Assert.InRange(Assert.NotNull(signal.DeliveryAtUtc), dueUtc, dueUtc.AddSeconds(15));

        // PostgreSQL guarda microsegundos.
        static bool Same(DateTime stored, DateTime expected) => (stored - expected).Duration() < TimeSpan.FromMilliseconds(1);
    }

    /// <summary>Las veces que Meta recibió el pedido de retirar ese Flow.</summary>
    public int AskedFor(WhatsAppFlowBinding binding) => Meta.Deprecations.Count(call => call.MetaFlowId == binding.MetaFlowId);

    /// <summary>Espera a que se retire, y que Meta haya recibido el pedido una sola vez.</summary>
    public async Task AssertRetiredOnceAsync(params IReadOnlyCollection<WhatsAppFlowBinding> bindings)
    {
        foreach (var binding in bindings)
        {
            if (await TryUntilAsync(async () => (await ReadAsync(binding)).DeprecationState == WhatsAppFlowDeprecationState.Deprecated)) continue;
            var stored = await ReadAsync(binding);
            Assert.Fail($"The flow was never retired: {stored.DeprecationState?.ToString() ?? "unmarked"}, next look {stored.DeprecationNextCheckAtUtc:O}, "
                + $"now {UtcNow:O}. Signals left: {string.Join("; ", await SignalsAsync())}");
        }

        await QuietAsync();
        Assert.All(bindings, binding => Assert.Equal(1, AskedFor(binding)));
    }

    /// <summary>Las señales del retiro que faltan consumir, las que salen antes primero.</summary>
    public async Task<IReadOnlyList<Signal>> SignalsAsync() =>
        [.. (await PendingAsync<CheckWhatsAppFlowDeprecation>(Contract)).Select(pending => new Signal(pending.Message, pending.DeliveryAtUtc))];

    /// <summary>Los mensajes de ese contrato que faltan consumir, con la hora en que salen; null si es enseguida.</summary>
    public async Task<IReadOnlyList<(T Message, DateTime? DeliveryAtUtc)>> PendingAsync<T>(string contract)
        where T : IQueuedMessage
    {
        await using var connection = await ConnectAsync();
        await using var command = new NpgsqlCommand($"""
            SELECT convert_from(e.payload, 'UTF8'), e.delivery_at
            FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING (origin, effect_key, revision)
            WHERE e.contract = '{contract}' AND coalesce(f.status, 'ready') IN ('ready', 'sending') AND e.inserted_at > '{_lostUntil:O}'
            ORDER BY e.delivery_at NULLS FIRST, e.inserted_at
            """, connection);
        await using var rows = await command.ExecuteReaderAsync(Ct);
        var pending = new List<(T, DateTime?)>();
        while (await rows.ReadAsync(Ct))
        {
            pending.Add((JsonSerializer.Deserialize<T>(rows.GetString(0))!,
                await rows.IsDBNullAsync(1, Ct) ? null : rows.GetFieldValue<DateTime>(1)));
        }

        return pending;
    }

    /// <summary>Cuántas señales del retiro hubo en total.</summary>
    public Task<long> SignalCountAsync() => ScalarAsync<long>($"SELECT count(*) FROM dispatch.dispatch_events WHERE contract = '{Contract}'");

    /// <summary>
    /// Espera a que las colas de WhatsApp no tengan nada en camino. Lo agendado para más adelante no cuenta una vez que se publicó, y
    /// mientras ninguna copia consuma no hay nada que esperar.
    /// </summary>
    public async Task QuietAsync()
    {
        var moving = $"""
            FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING (origin, effect_key, revision)
            WHERE e.queue IN ('whatsapp', 'whatsappinbound') AND coalesce(f.status, 'ready') IN ('ready', 'sending') AND e.inserted_at > '{_lostUntil:O}'
              AND (e.published_at IS NULL OR coalesce(greatest(e.delivery_at, f.not_before), now()) <= now() + interval '1 second')
            """;
        if (!_consumes || await TryUntilAsync(async () => await ScalarAsync<long>("SELECT count(*) " + moving) == 0)) return;
        Assert.Fail("The WhatsApp queues never became quiet: " + await ScalarAsync<string>("""
            SELECT coalesce(string_agg(concat_ws(' ', e.contract, convert_from(e.payload, 'UTF8'), 'due', e.delivery_at, 'published', e.published_at,
                f.status, f.attempts, 'lease', f.lease_expires_at, 'not before', f.not_before), '; '), 'nothing left')
            """ + " " + moving));
    }

    /// <summary>
    /// Pasa el tiempo: las fechas del retiro, de los envíos, de lo que espera en la entrada y de sus señales se corren hacia atrás, y lo que
    /// venció en el medio se vuelve a publicar. Los relojes de la Api, de PostgreSQL y de RabbitMQ siguen en hora. Antes espera a que salga lo
    /// que está saliendo: una señal que se publica mientras tanto se quedaría en RabbitMQ con su fecha vieja.
    /// </summary>
    public async Task AdvanceAsync(TimeSpan by)
    {
        await QuietAsync();
        string[] moves =
        [
            """
            UPDATE tenant."WhatsAppFlowBindings" SET "DeprecationNextCheckAtUtc" = "DeprecationNextCheckAtUtc" - $1,
                "DeprecationLeaseExpiresAtUtc" = "DeprecationLeaseExpiresAtUtc" - $1
            """,
            """
            UPDATE tenant."WhatsAppFlowSessions" SET "SentAtUtc" = "SentAtUtc" - $1, "ExpiresAtUtc" = "ExpiresAtUtc" - $1
            """,
            """
            UPDATE identity."WhatsAppMessages" SET "OccurredAtUtc" = "OccurredAtUtc" - $1, "ReceivedAtUtc" = "ReceivedAtUtc" - $1,
                "NextAttemptAtUtc" = "NextAttemptAtUtc" - $1, "LeaseUntilUtc" = "LeaseUntilUtc" - $1
            """,
            """
            UPDATE dispatch.dispatch_effects SET not_before = not_before - $1, lease_expires_at = lease_expires_at - $1
            WHERE status IN ('ready', 'sending')
            """,
            $"""
            UPDATE dispatch.dispatch_events e SET delivery_at = e.delivery_at - $1, published_at = NULL, published_by = NULL,
                payload = CASE {ShiftedInside(nameof(CheckWhatsAppFlowDeprecation.DueUtc))} {ShiftedInside(nameof(DrainWhatsAppInbound.ResumeUntilUtc))}
                    ELSE e.payload END
            WHERE e.queue IN ('whatsapp', 'whatsappinbound') AND e.inserted_at > $2 AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f
                WHERE (f.origin, f.effect_key, f.revision) = (e.origin, e.effect_key, e.revision) AND f.status IN ('done', 'failed', 'review'))
            """,
        ];
        await using var connection = await ConnectAsync();
        foreach (var move in moves)
        {
            await using var command = new NpgsqlCommand(move, connection);
            command.Parameters.AddWithValue(by);
            if (move.Contains("$2", StringComparison.Ordinal)) command.Parameters.AddWithValue(_lostUntil);
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using var wake = new NpgsqlCommand("SELECT pg_notify('dispatch_ready', '')", connection);
        await wake.ExecuteNonQueryAsync(Ct);

        // La hora que viaja adentro de una señal.
        static string ShiftedInside(string field) => $$"""
            WHEN convert_from(e.payload, 'UTF8')::jsonb ->> '{{field}}' IS NOT NULL THEN
                convert_to(jsonb_set(convert_from(e.payload, 'UTF8')::jsonb, '{{{field}}}', to_jsonb(to_char(
                    ((convert_from(e.payload, 'UTF8')::jsonb ->> '{{field}}')::timestamptz - $1) AT TIME ZONE 'UTC',
                    'YYYY-MM-DD"T"HH24:MI:SS.US"Z"')))::text, 'UTF8')
            """;
    }

    /// <summary>RabbitMQ confirmó todo y perdió las colas: para la base ya salió, y nadie lo va a recibir.</summary>
    public async Task LoseQueuesAsync()
    {
        await ExecuteAsync("UPDATE dispatch.dispatch_events SET published_at = now(), published_by = 1, attempts = 1 WHERE published_at IS NULL");
        _lostUntil = await ScalarAsync<DateTime>("SELECT clock_timestamp()");
    }

    public static async Task<bool> TryUntilAsync(Func<Task<bool>> ready)
    {
        var waited = Stopwatch.StartNew();
        while (!await ready())
        {
            if (waited.Elapsed > Patience) return false;
            await Task.Delay(50, Ct);
        }

        return true;
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await ConnectAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = await ConnectAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>Una conexión de administración a la base de la prueba, que ve las filas de todas las organizaciones.</summary>
    public async Task<NpgsqlConnection> ConnectAsync()
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_factory.BootstrapConnectionString)
        {
            Database = _factory.DatabaseName,
        }.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    /// <summary>Guarda en una transacción, en el alcance de esa organización o en el de Plataforma.</summary>
    public async Task SaveAsync(Guid? organizationId, Func<IServiceProvider, CancellationToken, Task> write)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var organization = organizationId is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await write(scope.ServiceProvider, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    public async ValueTask DisposeAsync()
    {
        _operator?.Dispose();
        foreach (var host in _hosts) await host.DisposeAsync();
        await _factory.DisposeAsync();
    }

    /// <summary>Lo que Forms contesta al recibir una respuesta. Si no se dice otra cosa, la guarda.</summary>
    internal sealed class RecordSink : IStructuredRecordSink
    {
        public Error? Failure { get; set; }

        /// <summary>Corre cuando le llega una respuesta, antes de contestar.</summary>
        public Action? Receiving { get; set; }

        /// <summary>De qué envío era cada respuesta que guardó, una por vez que la guardó.</summary>
        public ConcurrentQueue<string> Saved { get; } = new();

        public Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct)
        {
            Receiving?.Invoke();
            if (Failure is { } failure) return Task.FromResult(Result.Failure<StructuredRecordReceipt>(failure));
            Saved.Enqueue(capture.SourceKey);
            var recordId = Guid.CreateVersion7();
            return Task.FromResult(Result.Success(new StructuredRecordReceipt(recordId, 1, "RET-1",
                new StructuredRecordCard(recordId, "RET-1", "Visita", CanReadValues: false, Values: null))));
        }
    }

    /// <summary>Cuántas veces una copia leyó o tocó los vínculos con los Flows.</summary>
    internal sealed class BindingQueries : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Install(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this)));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command)
        {
            if (command.CommandText.Contains("WhatsAppFlowBindings", StringComparison.Ordinal)
                || command.CommandText.Contains("flow_deprecations", StringComparison.Ordinal)) Interlocked.Increment(ref _count);
        }
    }
}
