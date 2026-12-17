using System.Net;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Fact]
    public async Task A_signed_inbound_message_wakes_the_two_business_drains_across_replicas()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await DeclareQueuesAsync(channel, ["outbox", "whatsappinbound"], ct);
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET rabbit=true, origin='local', generation=2 WHERE family IN ('outbox','whatsappinbound')
            """);
        Assert.Equal(2, await activate.ExecuteNonQueryAsync(ct));

        var phone = "dispatch-" + Guid.NewGuid().ToString("N")[..12];
        var wamid = "wamid.dispatch." + Guid.NewGuid().ToString("N");
        var sender = new OutboxDrainSignalTests.NotifyingChannelSender("local-reply");
        WebApplicationFactory<Program> Copy(bool consume) => app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", phone);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:AppSecret", WhatsAppInboundDrainTests.Secret);
            builder.UseSetting("WhatsApp:VerifyToken", "fixture-verify");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", consume ? "true" : "false");
            builder.UseSetting("Messaging:Outbox:DrainInBackground", consume ? "true" : "false");
            if (consume)
            {
                builder.UseSetting("FileDispatch:Enabled", "true");
                builder.UseSetting("FileDispatch:Origin", "local");
                builder.UseSetting("FileDispatch:AdditionalQueues", "outbox,whatsappinbound");
                builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
                builder.UseSetting("ConnectionStrings:file-publisher", publisher);
                builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            }
            builder.ConfigureTestServices(services =>
            {
                ApiFactory.RemoveNonWolverineHostedServices(services);
                if (consume) services.AddHostedService<FileDispatchHost>();
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer>(sp => new LocalReply(sp, sender.Key));
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
            });
        });

        await using var producer = Copy(false);
        using var client = producer.CreateClient();
        var delivered = sender.WaitForPayloadAsync(wamid);
        using var response = await WhatsAppInboundDrainTests.PostSignedWebhookAsync(client, phone, "+5491140000001", wamid, "Prueba");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(delivered.IsCompleted);
        await using var saved = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events WHERE queue='whatsappinbound' AND published_at IS NULL
            """);
        Assert.Equal(1L, await saved.ExecuteScalarAsync(ct));
        // El publicador ni siquiera existía cuando se confirmó el webhook.
        await using var consumer = Copy(true);
        using var listener = consumer.CreateClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await delivered.WaitAsync(timeout.Token);
        // La misma notificación, una vez que el productor y el consumidor ya están activos.
        using var repeat = await WhatsAppInboundDrainTests.PostSignedWebhookAsync(listener, phone, "+5491140000001", wamid, "Prueba");
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        await WaitForAsync(admin, """
            SELECT count(DISTINCT e.queue)=2 FROM dispatch.dispatch_events e
            JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
            WHERE e.queue IN ('outbox','whatsappinbound') AND f.status='done' AND e.published_at IS NOT NULL
            """, null, timeout.Token);
        await using var scheduled = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events WHERE queue='outbox' AND delivery_at IS NOT NULL
            """);
        Assert.True((long)(await scheduled.ExecuteScalarAsync(ct))! > 0);
        await WaitForAsync(admin, $"""
            SELECT (SELECT count(*)=1 AND bool_and("ProcessedAtUtc" IS NOT NULL AND "Status"='Processed')
                    FROM identity."WhatsAppMessages" WHERE "Wamid"='{wamid}' AND "EventType"='inbound')
               AND (SELECT count(*)=1 AND bool_and("Status"='Sent' AND "Attempts"=1 AND "LeaseId" IS NULL)
                    FROM platform."OutboxMessages" WHERE "Channel"='{sender.Key}')
            """, null, timeout.Token);
        Assert.Equal(0u, await channel.MessageCountAsync("failed.whatsappinbound", timeout.Token));
        Assert.Equal(0u, await channel.MessageCountAsync("failed.outbox", timeout.Token));
    }

    // Solo se sustituyen el destinatario de la entrada y el canal de salida.
    private sealed class LocalReply(IServiceProvider services, string channel) : IWhatsAppInboundConsumer
    {
        public Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct) =>
            OutboxDrainSignalTests.EnqueuePayloadAsync(services, channel, context.Message.Wamid);
    }
}
