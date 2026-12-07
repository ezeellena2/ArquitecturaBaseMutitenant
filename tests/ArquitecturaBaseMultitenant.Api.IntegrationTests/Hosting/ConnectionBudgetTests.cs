using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §6 (B1): comprueba que una sola pieza (<see cref="DatabaseConnections"/>) arme las cuatro cadenas con sus
/// topes efectivos por copia (App 100, Messaging 3, Jobs 2 y Health 1 = 106), que cada consumidor use su pool aislado y
/// que ningún otro archivo de <c>src/</c> salvo el arranque de <c>Program.cs</c> lea <c>appdb</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class ConnectionBudgetTests(ApiFactory factory)
{
    static partial void VerifyFormsPool(IServiceProvider scopedProvider);

    [Fact]
    public async Task Effective_connection_pools_follow_adr_0076_budget_across_all_usages()
    {
        var connections = factory.Services.GetRequiredService<DatabaseConnections>();

        var app = new NpgsqlConnectionStringBuilder(connections.App);
        var messaging = new NpgsqlConnectionStringBuilder(connections.Messaging);
        var jobs = new NpgsqlConnectionStringBuilder(connections.Jobs);
        var health = new NpgsqlConnectionStringBuilder(connections.Health);

        Assert.Equal(100, app.MaxPoolSize);
        Assert.Equal(3, messaging.MaxPoolSize);
        Assert.Equal(2, jobs.MaxPoolSize);
        Assert.Equal(1, health.MaxPoolSize);
        Assert.Equal(106, app.MaxPoolSize + messaging.MaxPoolSize + jobs.MaxPoolSize + health.MaxPoolSize);

        Assert.All([app, messaging, jobs, health], pool =>
        {
            Assert.True(pool.Pooling);
            Assert.Equal(0, pool.MinPoolSize);
        });
        var jobLocks = new NpgsqlConnectionStringBuilder(connections.JobLocks);
        Assert.False(jobLocks.Pooling);
        // La conexión del lock queda quieta mientras corre el trabajo: sin latido, un corte por inactividad de la red
        // soltaría el lock con la corrida viva y otra copia entraría.
        Assert.Equal(DatabaseConnections.JobLockKeepAliveSeconds, jobLocks.KeepAlive);
        Assert.Equal(5, new[] { app.ApplicationName, messaging.ApplicationName, jobs.ApplicationName, health.ApplicationName, jobLocks.ApplicationName }
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Same(connections, factory.Services.GetRequiredService<DatabaseConnections>());

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(100, new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString()).MaxPoolSize);

        var healthDataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        Assert.Equal(1, new NpgsqlConnectionStringBuilder(healthDataSource.ConnectionString).MaxPoolSize);

        var idempotency = factory.Services.GetRequiredService<IIdempotencyStore>();
        Assert.Equal(100, new NpgsqlConnectionStringBuilder(ExtractConnectionString(idempotency)).MaxPoolSize);

        VerifyFormsPool(scope.ServiceProvider);
    }

    [Fact]
    public void Pools_stay_isolated_and_enforce_limits_even_when_base_connection_disables_pooling()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] =
                    "Host=127.0.0.1;Port=5432;Database=budget;Username=mt_app;Password=test;Pooling=false;Minimum Pool Size=10;Application Name=custom",
                ["Database:Pools:App"] = "4",
                ["Database:Pools:Messaging"] = "2",
                ["Database:Pools:Jobs"] = "2",
                ["Database:Pools:Health"] = "1",
            })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddLogging();
        services.AddOptions<DatabasePoolOptions>().BindConfiguration(DatabasePoolOptions.SectionName);
        using var provider = services.AddPersistence(configuration).BuildServiceProvider();

        var connections = provider.GetRequiredService<DatabaseConnections>();
        var messaging = new NpgsqlConnectionStringBuilder(connections.Messaging);
        var jobs = new NpgsqlConnectionStringBuilder(connections.Jobs);

        Assert.Equal(4, new NpgsqlConnectionStringBuilder(connections.App).MaxPoolSize);
        Assert.Equal(2, messaging.MaxPoolSize);
        Assert.Equal(2, jobs.MaxPoolSize);
        Assert.Equal(1, new NpgsqlConnectionStringBuilder(connections.Health).MaxPoolSize);
        Assert.NotEqual(connections.Messaging, connections.Jobs);
        Assert.Equal("custom:messaging", messaging.ApplicationName);
        Assert.Equal("custom:jobs", jobs.ApplicationName);
        var jobLocks = new NpgsqlConnectionStringBuilder(connections.JobLocks);
        Assert.False(jobLocks.Pooling);
        Assert.Equal("custom:job-locks", jobLocks.ApplicationName);
    }

    [Fact]
    public void Each_background_options_class_is_registered_once()
    {
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddInfrastructure(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=5432;Database=budget;Username=mt_app;Password=test",
                ["ConnectionStrings:cache"] = "localhost:6379",
                ["Authentication:Issuer"] = "https://localhost:5174/",
            })
            .Build(), new BudgetEnvironment());

        Assert.Equal(1, CountOptionsConfigurations<DatabasePoolOptions>(services));
        Assert.Equal(1, CountOptionsConfigurations<QueueOptions>(services));
        Assert.Equal(1, CountOptionsConfigurations<ScheduledJobOptions>(services));
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(DatabaseConnections));
    }

    private static int CountOptionsConfigurations<TOptions>(IServiceCollection services) where TOptions : class =>
        services.Count(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<TOptions>));

    private sealed class BudgetEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "ArquitecturaBaseMultitenant.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void Only_database_connections_and_program_startup_read_appdb_in_src()
    {
        var srcRoot = Path.Combine(RepoRoot(), "src");
        var readers = Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
            .Where(file =>
            {
                var source = File.ReadAllText(file);
                return source.Contains("GetConnectionString(\"appdb\")", StringComparison.Ordinal)
                    || source.Contains("ConnectionStrings:appdb", StringComparison.Ordinal);
            })
            .Select(file => Path.GetRelativePath(srcRoot, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
        [
            "ArquitecturaBaseMultitenant.Api/Program.cs",
            "ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseConnections.cs",
        ], readers);
    }

    private static string ExtractConnectionString(object store)
    {
        var field = store.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.FieldType == typeof(string));
        return (string)field.GetValue(store)!;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ArquitecturaBaseMultitenant.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Solution root not found.");
    }
}
