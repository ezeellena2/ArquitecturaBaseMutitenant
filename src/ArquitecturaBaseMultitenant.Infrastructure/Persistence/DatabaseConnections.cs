using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>
/// Arma las cadenas de conexión PostgreSQL por copia con sus topes propios de pool (ADR 0076 §6):
/// <see cref="App"/> (EF, idempotencia, barrera de formularios y outbox), <see cref="Cache"/> (lecturas en scope propio de
/// <c>SharedCache</c>, aisladas de las transacciones de <c>UnitOfWork</c>), <see cref="Messaging"/> (Wolverine),
/// <see cref="Jobs"/> (Hangfire) y <see cref="Health"/> (<c>/health</c>), más <see cref="JobLocks"/>, sin pool, para el lock
/// de cada trabajo recurrente mientras corre (a lo sumo una por worker de Hangfire). Es la única pieza fuera del arranque
/// de <c>Program.cs</c> que lee <c>ConnectionStrings:appdb</c>.
/// </summary>
public sealed class DatabaseConnections
{
    private const string MissingMessage =
        "Missing connection string 'ConnectionStrings:appdb'. Start the API from the AppHost.";

    private readonly string? _app;
    private readonly string? _cache;
    private readonly string? _messaging;
    private readonly string? _jobs;
    private readonly string? _health;
    private readonly string? _jobLocks;

    private DatabaseConnections(string? rawConnectionString, DatabasePoolOptions pools)
    {
        ArgumentNullException.ThrowIfNull(pools);

        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            return;
        }

        _app = BuildPoolConnection(rawConnectionString, "app", pools.App);
        _cache = BuildPoolConnection(rawConnectionString, "cache", pools.Cache);
        _messaging = BuildPoolConnection(rawConnectionString, "messaging", pools.Messaging);
        _jobs = BuildPoolConnection(rawConnectionString, "jobs", pools.Jobs);
        _health = BuildPoolConnection(rawConnectionString, "health", pools.Health);
        _jobLocks = BuildUnpooledConnection(rawConnectionString, "job-locks");
    }

    public bool HasConnection => _app is not null;

    public string App => _app ?? throw new InvalidOperationException(MissingMessage);

    public string Cache => _cache ?? throw new InvalidOperationException(MissingMessage);

    public string Messaging => _messaging ?? throw new InvalidOperationException(MissingMessage);

    public string Jobs => _jobs ?? throw new InvalidOperationException(MissingMessage);

    public string Health => _health ?? throw new InvalidOperationException(MissingMessage);

    /// <summary>
    /// Latido de la conexión del lock, que queda quieta mientras dura el trabajo: un balanceador o un firewall que corta las
    /// conexiones inactivas soltaría el lock con la corrida viva.
    /// </summary>
    public const int JobLockKeepAliveSeconds = 30;

    /// <summary>Sin pool: cerrar la conexión suelta el advisory lock de sesión que tomó (<c>ScheduledJobLocks</c>).</summary>
    public string JobLocks => _jobLocks ?? throw new InvalidOperationException(MissingMessage);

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

    // La cadena original se usa solo al arrancar. Devolverla a un pool propio dejaría una sesión ociosa por copia.
    internal static NpgsqlConnection ForRoleValidation(string connectionString) =>
        new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, MinPoolSize = 0 }.ConnectionString);

    // El receptor de archivos usa su propio rol. Libera la sesión antes de tocar el almacenamiento.
    internal static string FileReceiver(string connectionString) => BuildPoolConnection(connectionString, "files", 1);

    private static string BuildPoolConnection(string rawConnectionString, string poolKey, int maxPoolSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoolSize, 1);

        var builder = new NpgsqlConnectionStringBuilder(rawConnectionString)
        {
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = maxPoolSize,
        };
        return Named(builder, poolKey);
    }

    private static string BuildUnpooledConnection(string rawConnectionString, string usageKey)
    {
        var builder = new NpgsqlConnectionStringBuilder(rawConnectionString) { Pooling = false };
        if (builder.KeepAlive <= 0)
        {
            builder.KeepAlive = JobLockKeepAliveSeconds;
        }

        return Named(builder, usageKey);
    }

    private static string Named(NpgsqlConnectionStringBuilder builder, string usageKey)
    {
        builder.ApplicationName = string.IsNullOrWhiteSpace(builder.ApplicationName)
            ? $"mt-{usageKey}"
            : $"{builder.ApplicationName}:{usageKey}";

        return builder.ConnectionString;
    }
}
