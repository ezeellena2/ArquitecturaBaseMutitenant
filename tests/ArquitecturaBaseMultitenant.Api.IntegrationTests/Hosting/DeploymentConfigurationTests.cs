using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

public sealed class DeploymentConfigurationTests
{
    [Fact]
    public void File_transport_requires_distinct_roles_on_the_application_database()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=localhost;Database=budget;Username=mt_app",
            ["ConnectionStrings:file-publisher"] = "Host=localhost;Database=budget;Username=file_publisher",
            ["ConnectionStrings:file-receiver"] = "Host=localhost;Database=budget;Username=file_receiver",
            ["ConnectionStrings:file-broker"] = "amqp://files:example@localhost",
            ["FileDispatch:Origin"] = "local"
        }).Build();
        var database = DatabaseConnections.FromConfiguration(configuration, new DatabasePoolOptions());
        Assert.False(FileDispatchSettings.Read(configuration, database).Broker.AutomaticRecoveryEnabled);
        foreach (var (key, value) in new[]
        {
            ("FileDispatch:Origin", ""),
            ("ConnectionStrings:file-broker", "https://localhost"),
            ("ConnectionStrings:file-publisher", "Host=localhost;Database=budget;Username=mt_app"),
            ("ConnectionStrings:file-receiver", "Host=localhost;Database=other;Username=file_receiver"),
            ("ConnectionStrings:file-receiver", "Host=other;Database=budget;Username=file_receiver"),
        })
        {
            var previous = configuration[key];
            configuration[key] = value;
            Assert.Throws<InvalidOperationException>(() => FileDispatchSettings.Read(configuration, database));
            configuration[key] = previous;
        }
    }

    [Fact]
    public void B1ms_allows_two_versions_with_the_file_transport_and_operational_headroom()
    {
        var configuration = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json").AddJsonFile("despliegue/b1ms.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] = "Host=localhost;Database=budget;Username=mt_app;Maximum Pool Size=100"
            }).Build();
        var options = configuration.GetRequiredSection(DatabasePoolOptions.SectionName).Get<DatabasePoolOptions>()!;
        var schedule = configuration.GetRequiredSection(ScheduledJobOptions.SectionName).Get<ScheduledJobOptions>()!;
        var connections = DatabaseConnections.FromConfiguration(configuration, options);
        var pools = new[] { connections.App, connections.Cache, connections.Jobs, connections.Messaging, connections.Health }
            .Select(value => new NpgsqlConnectionStringBuilder(value)).ToArray();
        Assert.All(pools, pool => Assert.True(pool.Pooling && pool.MinPoolSize == 0 && pool.MaxPoolSize > 0));
        Assert.Equal(5, pools.Select(pool => pool.ApplicationName).Distinct().Count());
        Assert.True(options.App >= 4 && options.Messaging >= 4 && options.Jobs >= 2);
        Assert.False(new NpgsqlConnectionStringBuilder(connections.JobLocks).Pooling);
        const int userSlots = 50 - 15;
        var receiver = new NpgsqlConnectionStringBuilder(DatabaseConnections.FileReceiver(
            "Host=localhost;Username=file_receiver;Pooling=false;Maximum Pool Size=100"));
        Assert.True(receiver.Pooling && receiver.MinPoolSize == 0);
        Assert.Equal(1, receiver.MaxPoolSize);
        const int copies = 2, operational = 3, headroom = 2, publisher = 1;
        var perCopy = pools.Sum(pool => pool.MaxPoolSize) + schedule.WorkerCount + publisher + receiver.MaxPoolSize;
        Assert.InRange(copies * perCopy + operational, 1, userSlots - headroom);
    }
}
