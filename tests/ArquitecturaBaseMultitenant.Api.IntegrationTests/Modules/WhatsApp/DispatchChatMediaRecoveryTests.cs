using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_last_attachments_survive_a_failed_download_and_a_replica_change_without_the_rescue_job(bool historical)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = limit.Token;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        // «work»: darle permisos al operador de abajo deja la señal que revisa «Chats esperando».
        string[] queues = ["whatsapp", "whatsappinbound", "outbox", "work"];
        await DeclareQueuesAsync(channel, queues, ct);
        await ActivateRoutesAsync(admin, queues, ct);
        // La descarga de Meta valida que ambos identificadores sean numéricos.
        var platform = RandomNumberGenerator.GetInt32(100_000_000, 500_000_000).ToString(CultureInfo.InvariantCulture);
        var business = RandomNumberGenerator.GetInt32(500_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture);
        await using var configured = WhatsAppAttentionJourney.Host(app, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = platform,
            ["WhatsApp:AccessToken"] = WhatsAppAttentionJourney.Token,
        }).WithFakeCloud();

        WebApplicationFactory<Program> Copy(WhatsAppChatFileDownloadTests.MetaMedia? media) =>
            configured.WithWebHostBuilder(builder =>
            {
                if (media is not null)
                {
                    builder.UseSetting("WhatsApp:ProcessInboundInBackground", "true");
                    builder.UseSetting("FileDispatch:Enabled", "true");
                    builder.UseSetting("FileDispatch:Origin", "local");
                    builder.UseSetting("FileDispatch:AdditionalQueues", "whatsapp");
                    builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
                    builder.UseSetting("ConnectionStrings:file-publisher", publisher);
                    builder.UseSetting("ConnectionStrings:file-receiver", receiver);
                }
                builder.ConfigureTestServices(services =>
                {
                    ApiFactory.RemoveHostedServices(services);
                    services.AddHostedService<WhatsAppPlatformChannelBootstrap>();
                    if (media is null) return;
                    services.AddHostedService<DispatchHost>();
                    services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => media);
                });
            });

        await using var producer = Copy(null);
        using var owner = WhatsAppAttentionJourney.Client(producer);
        using var anonymous = WhatsAppAttentionJourney.Client(producer);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(app, producer, owner, ct);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, business, ct);
        Assert.True(connected.IsSuccessStatusCode);
        using var manager = await PlatformWhatsAppBotTests.OperatorAsync(producer);
        const string numberPath = "/api/platform/whatsapp/number";
        var number = (await WhatsAppAttentionJourney.JsonAsync(await manager.GetAsync(numberPath, ct), ct)).GetProperty("number");
        using var enabled = await manager.PutAsJsonAsync(numberPath,
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, ct);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        foreach (var phone in new[] { business, platform })
        {
            var body = WhatsAppChatFileDownloadTests.DocumentEvent(producer.Services.GetRequiredService<TimeProvider>(),
                phone, "wamid.recovery." + Guid.NewGuid().ToString("N"), WhatsAppAttentionJourney.NewPhone());
            using var response = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        await WhatsAppAttentionJourney.ProcessInboundAsync(producer, ct);
        await using var events = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events WHERE contract='whatsapp.download-chat-media'
            """);
        if (historical)
        {
            // Preparar solo en esta base de prueba el estado anterior al despliegue: hay adjuntos de negocio
            // pendientes pero todavía no existen ni sus señales ni sus reservas de RabbitMQ.
            await using var previous = admin.CreateCommand("""
                DELETE FROM dispatch.turn_reservations WHERE contract='whatsapp.download-chat-media';
                DELETE FROM dispatch.dispatch_events
                WHERE contract='whatsapp.download-chat-media' AND published_at IS NULL
                """);
            Assert.Equal(4, await previous.ExecuteNonQueryAsync(ct));
            Assert.Equal(0L, await events.ExecuteScalarAsync(ct));
            // Dos arranques descubren las mismas filas anteriores al corte. La marca evita avisos duplicados.
            async Task RecoverAsync()
            {
                await using var scope = producer.Services.CreateAsyncScope();
                var recovery = Assert.Single(scope.ServiceProvider.GetServices<ILocalDispatchRecovery>()
                    .OfType<WhatsAppChatMediaRescueJob>());
                await DispatchDevelopment.RecoverAsync(publisher, [recovery], ct);
            }
            await Task.WhenAll(RecoverAsync(), RecoverAsync());
        }
        Assert.Equal(2L, await events.ExecuteScalarAsync(ct));
        limit.CancelAfter(TimeSpan.FromSeconds(110));

        // La fila de Plataforma sigue visible al calcular el relevo, pero SKIP LOCKED no la puede reclamar.
        await using var blocker = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
        { Database = app.DatabaseName }.ConnectionString);
        await blocker.OpenAsync(ct);
        await using var held = await blocker.BeginTransactionAsync(ct);
        await using var row = new NpgsqlCommand("""
            SELECT "Id" FROM platform."PlatformWhatsAppChatFiles" FOR UPDATE
            """, blocker, held);
        Assert.IsType<Guid>(await row.ExecuteScalarAsync(ct));

        using (var unavailable = new WhatsAppChatFileDownloadTests.MetaMedia { Unavailable = true })
        await using (var first = Copy(unavailable))
        using (var listener = first.CreateClient())
        {
            await WaitForAsync(admin, """
                SELECT EXISTS (
                    SELECT 1 FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                    WHERE e.contract='whatsapp.download-chat-media' AND e.tenant_id IS NULL
                      AND f.status='ready' AND f.attempts=1 AND f.not_before IS NOT NULL)
                """, null, ct);
            await held.RollbackAsync(ct);
            await WaitForAsync(admin, """
                SELECT count(*)=2 AND bool_and(f.status='done')
                FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                WHERE e.contract='whatsapp.download-chat-media' AND e.delivery_at IS NULL
                """, null, ct);
            await using var attempts = admin.CreateCommand("""
                SELECT f.attempts FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                WHERE e.contract='whatsapp.download-chat-media' AND e.tenant_id IS NULL AND e.delivery_at IS NULL
                """);
            Assert.Equal(2, await attempts.ExecuteScalarAsync(ct));
            Assert.Equal(2, unavailable.Requests);
            await using var scheduled = admin.CreateCommand("""
                SELECT count(*) FROM dispatch.dispatch_events
                WHERE contract='whatsapp.download-chat-media' AND delivery_at IS NOT NULL
                """);
            Assert.Equal(2L, await scheduled.ExecuteScalarAsync(ct));
        }
        using var ready = new WhatsAppChatFileDownloadTests.MetaMedia();
        await using var next = Copy(ready);
        using var replacement = next.CreateClient();
        await WaitForAsync(admin, """
            SELECT count(*)=4 AND bool_and(f.status='done')
            FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
            WHERE e.contract='whatsapp.download-chat-media'
            """, null, ct);
        Assert.Equal(4L, await events.ExecuteScalarAsync(ct));
        Assert.Equal(4, ready.Requests);
        Assert.Equal(0u, await channel.MessageCountAsync("failed.whatsapp", ct));
        await using var marks = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.turn_reservations WHERE contract='whatsapp.download-chat-media'
            """);
        Assert.Equal(0L, await marks.ExecuteScalarAsync(ct));
        var platformFile = await VerifyAttachmentAsync(next, null, ct);
        Assert.NotEqual(platformFile, await VerifyAttachmentAsync(next, tenant, ct));
    }

    private static async Task<Guid> VerifyAttachmentAsync(WebApplicationFactory<Program> host, Guid? tenant, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = tenant is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var db = services.GetRequiredService<ApplicationDbContext>();
        WhatsAppChatFileBase link = tenant.HasValue
            ? await db.Set<WhatsAppChatFile>().AsNoTracking().SingleAsync(ct)
            : await db.Set<PlatformWhatsAppChatFile>().AsNoTracking().SingleAsync(ct);
        Assert.Equal(WhatsAppChatFileLinkState.Stored, link.State);
        Assert.Null(link.NextAttemptAtUtc);
        Assert.Null(link.MetaMediaId);
        var digest = Convert.ToHexStringLower(SHA256.HashData(WhatsAppChatFileDownloadTests.Bytes));
        StoredFileBase stored = tenant.HasValue
            ? await db.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Sha256 == digest, ct)
            : await db.Set<PlatformStoredFile>().AsNoTracking().SingleAsync(row => row.Sha256 == digest, ct);
        Assert.Equal(stored.Id, link.FileId);
        await using var payload = await services.GetRequiredService<IFileStore>().OpenReadAsync(stored.StorageKey, ct);
        Assert.NotNull(payload);
        using var copy = new MemoryStream();
        await payload.CopyToAsync(copy, ct);
        Assert.Equal(WhatsAppChatFileDownloadTests.Bytes, copy.ToArray());
        return stored.Id;
    }
}
