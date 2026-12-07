using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>
/// Arma las cuatro cadenas de conexión PostgreSQL por copia con sus topes propios de pool (ADR 0076 §6):
/// <see cref="App"/> (EF, idempotencia, barrera de formularios y outbox), <see cref="Messaging"/> (Wolverine),
/// <see cref="Jobs"/> (Hangfire) y <see cref="Health"/> (<c>/health</c>). Es la única pieza fuera del arranque de
/// <c>Program.cs</c> que lee <c>ConnectionStrings:appdb</c>.
/// </summary>
public sealed class DatabaseConnections
{
    private const string MissingMessage =
        "Missing connection string 'ConnectionStrings:appdb'. Start the API from the AppHost.";

    private readonly string? _app;
    private readonly string? _messaging;
    private readonly string? _jobs;
    private readonly string? _health;

    private DatabaseConnections(string? rawConnectionString, DatabasePoolOptions pools)
    {
        ArgumentNullException.ThrowIfNull(pools);

        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            return;
        }

        _app = BuildPoolConnection(rawConnectionString, "app", pools.App);
        _messaging = BuildPoolConnection(rawConnectionString, "messaging", pools.Messaging);
        _jobs = BuildPoolConnection(rawConnectionString, "jobs", pools.Jobs);
        _health = BuildPoolConnection(rawConnectionString, "health", pools.Health);
    }

    public bool HasConnection => _app is not null;

    public string App => _app ?? throw new InvalidOperationException(MissingMessage);

    public string Messaging => _messaging ?? throw new InvalidOperationException(MissingMessage);

    public string Jobs => _jobs ?? throw new InvalidOperationException(MissingMessage);

    public string Health => _health ?? throw new InvalidOperationException(MissingMessage);

    public static bool IsConfigured(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return !string.IsNullOrWhiteSpace(configuration.GetConnectionString("appdb"));
    }

    public static DatabaseConnections FromConfiguration(IConfiguration configuration, DatabasePoolOptions pools)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(pools);
        return new DatabaseConnections(configuration.GetConnectionString("appdb"), pools);
    }

    private static string BuildPoolConnection(string rawConnectionString, string poolKey, int maxPoolSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoolSize, 1);

        var builder = new NpgsqlConnectionStringBuilder(rawConnectionString)
        {
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = maxPoolSize,
        };
        builder.ApplicationName = string.IsNullOrWhiteSpace(builder.ApplicationName)
            ? $"mt-{poolKey}"
            : $"{builder.ApplicationName}:{poolKey}";

        return builder.ConnectionString;
    }
}
