using System.Collections.Concurrent;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Fact]
    public async Task Form_turns_drain_two_organizations_and_continue_past_the_limit_on_RabbitMQ()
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
        await DeclareQueuesAsync(channel, ["forms"], ct);
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET rabbit=true, origin='local', generation=2 WHERE family='forms'
            """);
        Assert.Equal(1, await activate.ExecuteNonQueryAsync(ct));
        await using var producer = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:ActionWorkerEnabled", "false");
            builder.ConfigureTestServices(ApiFactory.RemoveNonWolverineHostedServices);
        });
        var (owner, tenant, user) = await FormsTestData.BusinessAsync(app, producer, "Primera cola");
        using var first = owner;
        var (otherOwner, other, otherUser) = await FormsTestData.BusinessAsync(app, producer, "Segunda cola");
        using var second = otherOwner;
        var records = await FormActionFairnessTests.CaptureAsync(producer, tenant, user, 11);
        var extra = Assert.Single(await FormActionFairnessTests.CaptureAsync(producer, other, otherUser, 1));
        await using var counts = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events WHERE contract='forms.execute-action'
            """);
        Assert.Equal(2L, await counts.ExecuteScalarAsync(ct));

        var built = new ConcurrentQueue<Guid>();
        await using var consumer = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("FileDispatch:AdditionalQueues", "forms");
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            builder.UseSetting("Forms:ActionWorkerEnabled", "true");
            builder.ConfigureTestServices(services =>
            {
                ApiFactory.RemoveNonWolverineHostedServices(services);
                services.AddHostedService<FileDispatchHost>();
                services.RemoveAll<IFormActionEffect>();
                services.AddScoped<IFormActionEffect>(_ => new FormActionFairnessTests.SlowPdf(built));
            });
        });
        using var start = consumer.CreateClient();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        await WaitForAsync(admin, """
            SELECT count(*)>=3 AND bool_and(f.status IS NOT DISTINCT FROM 'done')
            FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
            WHERE e.contract='forms.execute-action'
            """, null, limit.Token);
        Assert.Equal(records.Append(extra).Order(), built.Order());
        Assert.Equal(11, await FormActionFairnessTests.CountAsync(producer, tenant, FormActionExecutionState.Done));
        Assert.Equal(1, await FormActionFairnessTests.CountAsync(producer, other, FormActionExecutionState.Done));
        await using var open = admin.CreateCommand("SELECT count(*) FROM dispatch.turn_reservations WHERE contract='forms.execute-action'");
        Assert.Equal(0L, await open.ExecuteScalarAsync(ct));
    }
}
