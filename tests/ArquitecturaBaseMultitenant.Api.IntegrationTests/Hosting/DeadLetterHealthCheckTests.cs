using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

[Collection(ApiTestGroup.Name)]
public sealed class DeadLetterHealthCheckTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Readiness_uses_the_last_sample_and_only_recent_failures_degrade_it()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Queues:DeadLetterHealthWindowMinutes", "2");
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                ApiFactory.RemoveNonWolverineHostedServices(services);
            });
        });
        using var client = host.CreateClient();
        var publisher = Assert.Single(host.Services.GetServices<IHealthCheckPublisher>());
        Assert.Equal(TimeSpan.FromSeconds(60),
            host.Services.GetRequiredService<IOptions<HealthCheckPublisherOptions>>().Value.Period);
        var report = new HealthReport(new Dictionary<string, HealthReportEntry>(), TimeSpan.Zero);

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await InsertDeadLetterAsync(connection, clock.GetUtcNow().AddMinutes(-3), Ct);
        await InsertDeadLetterAsync(connection, clock.GetUtcNow().AddHours(1), Ct);
        await publisher.PublishAsync(report, Ct);
        await AssertStatusAsync(client, "/health", "Healthy");

        await InsertDeadLetterAsync(connection, clock.GetUtcNow().AddMinutes(-1), Ct);
        clock.Advance(TimeSpan.FromSeconds(3));
        await AssertStatusAsync(client, "/health", "Healthy");
        await publisher.PublishAsync(report, Ct);
        clock.Advance(TimeSpan.FromSeconds(3));
        await AssertStatusAsync(client, "/health", "Degraded");
        await AssertStatusAsync(client, "/alive", "Healthy");

        clock.Advance(TimeSpan.FromMinutes(2));
        await publisher.PublishAsync(report, Ct);
        await AssertStatusAsync(client, "/health", "Healthy");
    }

    private static async Task InsertDeadLetterAsync(NpgsqlConnection connection, DateTimeOffset failedAtUtc, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO messaging.wolverine_dead_letters (id, body, message_type, sent_at, failed_at)
            VALUES (@id, @body, 'probe.dead-letter-health', @sentAt, @failedAt)
            """, connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("body", new byte[] { 1 });
        command.Parameters.AddWithValue("sentAt", failedAtUtc.AddHours(-1));
        command.Parameters.AddWithValue("failedAt", failedAtUtc);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task AssertStatusAsync(HttpClient client, string path, string status)
    {
        using var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(status, await response.Content.ReadAsStringAsync(Ct));
    }
}
