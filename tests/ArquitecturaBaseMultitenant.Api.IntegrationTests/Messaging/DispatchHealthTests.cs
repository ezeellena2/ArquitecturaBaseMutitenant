using System.Net;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    [Theory]
    [InlineData("4.3.9", false)]
    [InlineData("4.4.0", true)]
    [InlineData("4.10.1", true)]
    [InlineData("unknown", false)]
    public void Delayed_delivery_requires_a_compatible_broker(string version, bool supported) =>
        Assert.Equal(supported, DispatchWire.SupportsDeliveryTime(version));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rabbit_outage_degrades_readiness_and_recovers_without_stopping_the_api(bool consumeFiles)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var host = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("Queues:FileWorkerEnabled", consumeFiles.ToString());
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
        });
        using var client = host.CreateClient();
        var checks = host.Services.GetRequiredService<HealthCheckService>();
        if (!consumeFiles)
        {
            await ExpectAsync(HealthStatus.Degraded);
            Assert.Equal(1, await SwitchAsync(admin, 1, ct));
            await ReleaseAsync(host.Services, TimeSpan.Zero, ct);
        }
        await ExpectAsync(HealthStatus.Healthy);
        Assert.Equal(0L, (await broker.ExecAsync(["rabbitmqctl", "stop_app"], ct)).ExitCode);
        await ExpectAsync(HealthStatus.Degraded);
        using var response = await client.GetAsync("/health", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Degraded", await response.Content.ReadAsStringAsync(ct));
        using var alive = await client.GetAsync("/alive", ct);
        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
        if (consumeFiles)
        {
            Assert.Equal(1, await SwitchAsync(admin, 1, ct));
            await ReleaseAsync(host.Services, TimeSpan.Zero, ct);
            // El publicador no pudo entregar el pedido durante más de dos minutos.
            await using var delay = admin.CreateCommand("""
                UPDATE dispatch.dispatch_events SET delivery_at=now()-interval '3 minutes'
                WHERE contract='files.delete-stored-files' AND published_at IS NULL
                """);
            Assert.Equal(1, await delay.ExecuteNonQueryAsync(ct));
            await CheckPanelsAsync(WorkState.Late, 1);
        }
        Assert.Equal(0L, (await broker.ExecAsync(["rabbitmqctl", "start_app"], ct)).ExitCode);
        if (!consumeFiles) await ReleaseAsync(host.Services, TimeSpan.Zero, ct);
        await ExpectAsync(HealthStatus.Healthy);
        if (consumeFiles)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await WaitForAsync(admin, "SELECT count(*)=1 FROM dispatch.dispatch_effects WHERE status='done'", null, timeout.Token);
            await CheckPanelsAsync(WorkState.UpToDate, 0);
        }

        async Task CheckPanelsAsync(WorkState expected, int items)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var jobs = scope.ServiceProvider.GetRequiredService<IPlatformScheduledJobService>();
            var work = scope.ServiceProvider.GetRequiredService<IPlatformStuckWorkService>();
            Assert.NotEmpty((await jobs.ListAsync(ct)).Value.Jobs);
            var files = Assert.Single((await work.ListAsync(ct)).Value.Functions, row => row.Key == "files");
            Assert.Equal(expected, files.State);
            Assert.Equal(items, files.Items);
        }

        async Task ExpectAsync(HealthStatus status)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            while (true)
            {
                var report = await checks.CheckHealthAsync(x => x.Name == "rabbitmq", timeout.Token);
                Assert.Single(report.Entries);
                if (report.Status == status) return;
                await Task.Delay(100, timeout.Token);
            }
        }
    }
}
