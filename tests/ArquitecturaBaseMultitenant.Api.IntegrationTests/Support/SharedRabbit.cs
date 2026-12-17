using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Un broker por corrida. Cada base recibe su propio vhost y todas sus réplicas lo comparten.</summary>
internal sealed class SharedRabbit(string name, FileDispatchSettings settings, string[] queues) : IAsyncDisposable
{
    private static readonly string Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private static readonly string PublisherPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private static readonly string ReceiverPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private static readonly Lazy<Task<IContainer>> Server = new(StartAsync);
    private static readonly SemaphoreSlim Setup = new(1, 1);

    private static async Task<IContainer> StartAsync()
    {
        var server = new ContainerBuilder("rabbitmq:4.4-management")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "integration")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", Password)
            .WithPortBinding(5672, true)
            .WithPortBinding(15672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();
        await server.StartAsync();
        return server;
    }

    private static HttpClient Management(IContainer server)
    {
        var client = new HttpClient { BaseAddress = new Uri($"http://{server.Hostname}:{server.GetMappedPublicPort(15672)}/api/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"integration:{Password}")));
        return client;
    }

    internal static async Task<SharedRabbit> CreateAsync(ApiFactory app, CancellationToken ct)
    {
        var server = await Server.Value;
        var vhost = $"test_{Guid.NewGuid():N}";
        using var client = Management(server);
        using var created = await client.PutAsJsonAsync($"vhosts/{vhost}", new { }, ct);
        created.EnsureSuccessStatusCode();
        using var permissions = await client.PutAsJsonAsync($"permissions/{vhost}/integration",
            new { configure = ".*", write = ".*", read = ".*" }, ct);
        permissions.EnsureSuccessStatusCode();

        var options = new FileDispatchSettings
        {
            Origin = "local",
            Publisher = Role("file_publisher", PublisherPassword),
            Receiver = Role("file_receiver", ReceiverPassword),
            Broker = new ConnectionFactory
            {
                HostName = server.Hostname,
                Port = server.GetMappedPublicPort(5672),
                VirtualHost = vhost,
                UserName = "integration",
                Password = Password,
                AutomaticRecoveryEnabled = false
            }
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString;
        await using var db = new NpgsqlConnection(app.AdminConnectionString);
        await db.OpenAsync(ct);
        await using var names = new NpgsqlCommand("SELECT array_agg(family::text ORDER BY family) FROM dispatch.routes", db);
        var families = (string[])(await names.ExecuteScalarAsync(ct))!;
        // Los roles se crean en el servidor compartido. Solo se serializa la preparación, nunca el consumo.
        await Setup.WaitAsync(ct);
        try { await FileDispatchDevelopment.PrepareAsync(options, config, families, null, ct); }
        finally { Setup.Release(); }
        await using var activate = new NpgsqlCommand("""
            UPDATE dispatch.routes SET origin='local', generation=generation+1, rabbit=true
            WHERE generation=1 AND origin IS NULL AND NOT rabbit
            """, db);
        await activate.ExecuteNonQueryAsync(ct);
        return new SharedRabbit(vhost, options, families);

        string Role(string role, string password) => new NpgsqlConnectionStringBuilder(app.RuntimeConnectionString)
        {
            Username = role,
            Password = password
        }.ConnectionString;
    }

    internal void Configure(IWebHostBuilder builder)
    {
        builder.UseSetting("FileDispatch:Enabled", "true");
        builder.UseSetting("FileDispatch:Origin", settings.Origin);
        builder.UseSetting("FileDispatch:AdditionalQueues", string.Join(',', queues.Where(x => x != "files")));
        builder.UseSetting("ConnectionStrings:file-broker",
            $"amqp://integration:{Password}@{settings.Broker.HostName}:{settings.Broker.Port}/{name}");
        builder.UseSetting("ConnectionStrings:file-publisher", settings.Publisher);
        builder.UseSetting("ConnectionStrings:file-receiver", settings.Receiver);
    }

    public async ValueTask DisposeAsync()
    {
        using var client = Management(await Server.Value);
        using var result = await client.DeleteAsync($"vhosts/{name}");
        result.EnsureSuccessStatusCode();
    }
}
