using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §6 (B1): comprueba que una sola pieza (<see cref="DatabaseConnections"/>) arme las cinco cadenas con pool por
/// copia (App 10, Cache 4, Messaging 4, Jobs 2 y Health 1 = 21) más la cadena sin pool de los locks, que las lecturas de
/// <c>SharedCache</c> no se traben cuando todas las conexiones de <c>App</c> están ocupadas por transacciones de
/// <c>UnitOfWork</c>, y que ningún otro archivo de <c>src/</c> salvo el arranque de <c>Program.cs</c> lea <c>appdb</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class ConnectionBudgetTests(ApiFactory factory)
{
    static partial void VerifyFormsPool(IServiceProvider scopedProvider);

    [Fact]
    public async Task Startup_role_validation_does_not_leave_an_extra_pool_per_replica()
    {
        var ct = TestContext.Current.CancellationToken;
        var runtime = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = true,
            ApplicationName = $"role-check-{Guid.NewGuid():N}"
        };
        await RuntimeRoleValidator.ValidateAsync(runtime.ConnectionString, ct);
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);
        await using var sessions = new NpgsqlCommand("""
            SELECT count(*) FROM pg_stat_activity WHERE datname = @database AND application_name = @application
            """, admin);
        sessions.Parameters.AddWithValue("database", factory.DatabaseName);
        sessions.Parameters.AddWithValue("application", runtime.ApplicationName);
        // El servidor puede tardar en retirar el backend que acaba de cerrar.
        for (var i = 0; i < 20 && await sessions.ExecuteScalarAsync(ct) is not 0L; i++) await Task.Delay(50, ct);
        Assert.Equal(0L, await sessions.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task Effective_connection_pools_follow_adr_0076_budget_across_all_usages()
    {
        var connections = factory.Services.GetRequiredService<DatabaseConnections>();

        var app = new NpgsqlConnectionStringBuilder(connections.App);
        var cache = new NpgsqlConnectionStringBuilder(connections.Cache);
        var messaging = new NpgsqlConnectionStringBuilder(connections.Messaging);
        var jobs = new NpgsqlConnectionStringBuilder(connections.Jobs);
        var health = new NpgsqlConnectionStringBuilder(connections.Health);

        Assert.Equal(10, app.MaxPoolSize);
        Assert.Equal(4, cache.MaxPoolSize);
        Assert.Equal(4, messaging.MaxPoolSize);
        Assert.Equal(2, jobs.MaxPoolSize);
        Assert.Equal(1, health.MaxPoolSize);
        Assert.Equal(21, app.MaxPoolSize + cache.MaxPoolSize + messaging.MaxPoolSize + jobs.MaxPoolSize + health.MaxPoolSize);

        Assert.All([app, cache, messaging, jobs, health], pool =>
        {
            Assert.True(pool.Pooling);
            Assert.Equal(0, pool.MinPoolSize);
        });
        var jobLocks = new NpgsqlConnectionStringBuilder(connections.JobLocks);
        Assert.False(jobLocks.Pooling);
        // La conexión del lock queda quieta mientras corre el trabajo: sin latido, un corte por inactividad de la red
        // soltaría el lock con la corrida viva y otra copia entraría.
        Assert.Equal(DatabaseConnections.JobLockKeepAliveSeconds, jobLocks.KeepAlive);
        Assert.Equal(6, new[] { app.ApplicationName, cache.ApplicationName, messaging.ApplicationName, jobs.ApplicationName, health.ApplicationName, jobLocks.ApplicationName }
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Same(connections, factory.Services.GetRequiredService<DatabaseConnections>());

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(10, new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString()).MaxPoolSize);

        var healthDataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        Assert.Equal(1, new NpgsqlConnectionStringBuilder(healthDataSource.ConnectionString).MaxPoolSize);

        var idempotency = factory.Services.GetRequiredService<IIdempotencyStore>();
        Assert.Equal(10, new NpgsqlConnectionStringBuilder(ExtractConnectionString(idempotency)).MaxPoolSize);

        VerifyFormsPool(scope.ServiceProvider);
    }

    [Fact]
    public async Task Shared_cache_reads_inside_transactions_do_not_deadlock_when_app_pool_is_saturated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var tinyPoolHost = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Pools:App", "2");
            builder.UseSetting("Database:Pools:Cache", "2");
        });

        var connections = tinyPoolHost.Services.GetRequiredService<DatabaseConnections>();
        Assert.Equal(2, new NpgsqlConnectionStringBuilder(connections.App).MaxPoolSize);
        Assert.Equal(2, new NpgsqlConnectionStringBuilder(connections.Cache).MaxPoolSize);

        var enteredAll = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived = 0;
        var tenantId = Guid.NewGuid();

        async Task RunSaturatedTransactionAsync()
        {
            await using var scope = tinyPoolHost.Services.CreateAsyncScope();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var features = scope.ServiceProvider.GetRequiredService<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching.ITenantFeatureCache>();

            var result = await uow.ExecuteInTransactionAsync(async token =>
            {
                if (Interlocked.Increment(ref arrived) == 2)
                {
                    enteredAll.TrySetResult();
                }

                await enteredAll.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
                _ = await features.ListAsync(tenantId, token);
                return ArquitecturaBaseMultitenant.Domain.Results.Result.Success();
            }, CommitPolicy.OnSuccess, ct);

            Assert.True(result.IsSuccess);
        }

        // Las 2 conexiones del pool App están tomadas a la vez por 2 transacciones abiertas, y otras 4 esperan turno:
        // sin el pool Cache separado, las 2 transacciones activas se trabarían pidiendo una 3.ª conexión de App.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => RunSaturatedTransactionAsync()));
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
        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType ==
            typeof(ArquitecturaBaseMultitenant.Infrastructure.Queues.FileDispatchHost));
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
