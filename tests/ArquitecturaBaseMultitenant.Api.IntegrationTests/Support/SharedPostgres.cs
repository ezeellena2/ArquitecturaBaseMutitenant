using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// El PostgreSQL de toda la corrida. La plantilla se migra una sola vez, con el bootstrap real y el esquema de aislamiento,
/// y cada <see cref="ApiFactory"/> recibe una copia propia con <c>CREATE DATABASE … TEMPLATE</c>, que tarda menos de un
/// segundo. Antes cada fábrica levantaba su contenedor y corría las migraciones, y eso se llevaba casi toda la suite.
/// En la PC la plantilla queda guardada entre corridas (<see cref="TemplateImage"/>); en el CI se migra siempre.
/// Los roles <c>mt_owner</c> y <c>mt_app</c> son del servidor y tienen una sola clave por corrida; la prueba que cambia
/// roles o crea bases sueltas usa <see cref="ApiFactory.WithOwnServer"/>. Testcontainers lo borra al terminar el proceso.
/// </summary>
internal static class SharedPostgres
{
    private const string Template = "appdb_template";

    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(StartAsync);

    internal static string OwnerPassword { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    internal static string RuntimePassword { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>La conexión de superusuario a la base <c>postgres</c> del servidor; el servidor ya arrancó.</summary>
    internal static string ServerConnectionString => Container.Value.GetAwaiter().GetResult().GetConnectionString();

    /// <summary>Copia la plantilla en una base nueva y le da su propia identidad de caché; devuelve su nombre.</summary>
    internal static async Task<string> CreateDatabaseAsync(CancellationToken ct)
    {
        var server = (await Container.Value).GetConnectionString();
        var database = $"appdb_{Guid.NewGuid():N}";
        await ExecuteAsync(server, $"""CREATE DATABASE "{database}" TEMPLATE "{Template}" OWNER mt_owner""", ct);
        // La migración CacheTagGenerations sortea la identidad que entra en toda clave del Redis compartido: una copia la
        // hereda de la plantilla, y dos fábricas leerían las entradas de la otra si no se vuelve a sortear.
        await ExecuteAsync(ForDatabase(server, database), $"""
            UPDATE platform."CacheTagVersions" SET "Generation" = floor(random() * 9007199254740991)::bigint
            WHERE "Tag" = '{CacheTags.Database}'
            """, ct, expectedRows: 1);
        return database;
    }

    /// <summary>Borra la copia de una fábrica y corta las conexiones que su host dejó en el pool.</summary>
    internal static async Task DropDatabaseAsync(string database) =>
        await ExecuteAsync((await Container.Value).GetConnectionString(),
            $"""DROP DATABASE IF EXISTS "{database}" WITH (FORCE)""", CancellationToken.None);

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        var saved = TemplateImage.Name();
        var migrated = saved is not null && await TemplateImage.ExistsAsync(saved, CancellationToken.None);
        // Todas las fábricas que corren en paralelo comparten este servidor: el tope de 100 conexiones no alcanza.
        // Se borra al terminar, así que no espera al disco: abrir la plantilla guardada con fsync tarda más de 15 segundos.
        var builder = new PostgreSqlBuilder(migrated ? saved! : "postgres:18.3").WithDatabase("postgres")
            .WithCommand("-c", "max_connections=1000", "-c", "fsync=off");
        var container = (saved is null ? builder : builder.WithEnvironment("PGDATA", TemplateImage.DataDirectory)).Build();
        await container.StartAsync();
        var server = container.GetConnectionString();
        if (migrated) await UseCurrentPasswordsAsync(server);
        else await MigrateTemplateAsync(server);
        if (saved is not null && !migrated)
        {
            await ExecuteAsync(server, "CHECKPOINT", CancellationToken.None);
            await TemplateImage.SaveAsync(container.Id, saved, CancellationToken.None);
        }

        await ExecuteAsync(server, $"""ALTER DATABASE "{Template}" WITH IS_TEMPLATE true ALLOW_CONNECTIONS false""",
            CancellationToken.None);
        return container;
    }

    /// <summary>Los roles vienen en la plantilla guardada, con las claves de la corrida que la armó.</summary>
    private static async Task UseCurrentPasswordsAsync(string server)
    {
        await using var connection = new NpgsqlConnection(ForDatabase(server, "postgres"));
        await connection.OpenAsync();
        await DatabaseBootstrapExtensions.EnsureRoleAsync(connection, "mt_owner", OwnerPassword, CancellationToken.None);
        await DatabaseBootstrapExtensions.EnsureRoleAsync(connection, "mt_app", RuntimePassword, CancellationToken.None);
    }

    private static async Task MigrateTemplateAsync(string server)
    {
        // Sin pool: CREATE DATABASE … TEMPLATE falla si queda una sola conexión abierta a la plantilla.
        var admin = TemplateConnectionString(server, "mt_owner", OwnerPassword);
        var runtime = TemplateConnectionString(server, "mt_app", RuntimePassword);
        await DatabaseBootstrapExtensions.BootstrapAsync(ForDatabase(server, "postgres"), admin, runtime, CancellationToken.None);
        await using var connection = new NpgsqlConnection(admin);
        await IsolationSchema.ApplyAsync(connection, CancellationToken.None);
    }

    private static string TemplateConnectionString(string server, string role, string password) =>
        new NpgsqlConnectionStringBuilder(ForDatabase(server, Template)) { Username = role, Password = password }
            .ConnectionString;

    private static string ForDatabase(string server, string database) =>
        new NpgsqlConnectionStringBuilder(server) { Database = database, Pooling = false }.ConnectionString;

    private static async Task ExecuteAsync(string connectionString, string sql, CancellationToken ct, int? expectedRows = null)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        var rows = await command.ExecuteNonQueryAsync(ct);
        if (expectedRows is { } expected && rows != expected)
            throw new InvalidOperationException($"Expected {expected} row(s) from the shared test database, got {rows}.");
    }
}
