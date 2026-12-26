using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// Cuánto limpia por segundo cada trabajo espaciado, con la base real y el rol de la app, contra lo que junta entre una pasada y la
/// siguiente una instalación de mil organizaciones y diez mil personas con uso intenso. Son mediciones: se corren a mano antes de
/// espaciar un trabajo. Siembra una muestra, la limpia en una corrida y proyecta a los cinco minutos que tiene cada una. También mide cuánto
/// tarda la baja de una cuenta con años de uso, que limpia cada organización en una transacción y tiene los mismos cinco minutos.
/// </summary>
public sealed partial class CleanupCapacityTests(ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Diez mil personas que abren veinte avisos por día.</summary>
    [Fact(Explicit = true)]
    public Task Read_marks_of_a_day_fit_in_one_run() => MeasureAsync<NotificationReadCleanupJob>(200_000, 50_000,
        """SELECT count(*) FROM identity."NotificationReads" """, world => world.ExecuteAsync("""
            INSERT INTO identity."NotificationReads" ("Id", "UserId", "NotificationId", "ReadAtUtc")
            SELECT gen_random_uuid(), gen_random_uuid(), 'aviso-' || n, now() - interval '91 days' FROM generate_series(1, @rows) AS n
            """, 50_000));

    /// <summary>
    /// Un día entero sin Redis, con un contador global por persona cada diez minutos, y por organización uno por contacto y por
    /// minuto con actividad.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Quota_counters_of_a_day_fit_in_one_run() => MeasureAsync<RateLimitCounterCleanupJob>(2_500_000, 200_000,
        """SELECT (SELECT count(*) FROM platform."RateLimitCounters") + (SELECT count(*) FROM tenant."WindowQuotaCounters")""", async world =>
        {
            await world.ExecuteAsync("""
                INSERT INTO platform."RateLimitCounters" ("Key", "Count", "ExpiresAtUtc")
                SELECT 'medicion:' || n, 1, now() - interval '1 hour' FROM generate_series(1, @rows) AS n
                """, 100_000);
            await world.ExecuteAsync("""
                INSERT INTO tenant."WindowQuotaCounters" ("TenantId", "Purpose", "WindowKey", "SubjectHash", "Count", "ExpiresAtUtc")
                SELECT (@organizations)[1 + n % cardinality(@organizations)], 3, 'utc-minute:' || n, lpad(to_hex(n), 64, '0'), 1, now() - interval '1 hour'
                FROM generate_series(1, @rows) AS n
                """, 100_000);
        });

    /// <summary>Diez mil personas con cincuenta pedidos que crean o envían, con su respuesta guardada, y diez vínculos durables.</summary>
    [Fact(Explicit = true)]
    public Task Idempotency_keys_of_a_day_fit_in_one_run() => MeasureAsync<IdempotencyCleanupJob>(600_000, 120_000,
        """SELECT (SELECT count(*) FROM platform."IdempotencyKeys") + (SELECT count(*) FROM tenant."DurableIdempotencyBindings")""", async world =>
        {
            await world.ExecuteAsync("""
                INSERT INTO platform."IdempotencyKeys" ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc",
                    "ResponseStatusCode", "ResponseBody")
                SELECT gen_random_uuid(), (@organizations)[1 + n % cardinality(@organizations)], gen_random_uuid(), gen_random_uuid(),
                    repeat('a', 64), '/api/medicion', now() - interval '25 hours', now() - interval '1 hour', 201, repeat(md5(n::text), 32)
                FROM generate_series(1, @rows) AS n
                """, 100_000);
            var binding = DurableIdempotencyBinding.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "medicion", "/api/medicion",
                new string('a', 64), Guid.CreateVersion7(), World.UtcNow.AddDays(-40));
            await world.SaveAsync(binding);
            await world.CopyAsync("tenant", "DurableIdempotencyBindings", binding.Id, 20_000,
                ("OwnerUserId", "gen_random_uuid()"), ("Key", "gen_random_uuid()"), ("TargetId", "gen_random_uuid()"));
        });

    private async Task MeasureAsync<TJob>(int day, int sample, string pending, Func<World, Task> seed, int organizations = 200)
        where TJob : IScheduledJob
    {
        await using var world = await World.StartAsync(organizations);
        await seed(world);
        await world.AnalyzeAsync();
        var before = await world.ScalarAsync(pending);
        Assert.True(before >= sample, $"Seeded {before} rows, not {sample}.");

        await using var scope = world.Factory.Services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<TJob>();
        var elapsed = Stopwatch.StartNew();
        await job.RunAsync(Ct);
        elapsed.Stop();

        var cleaned = before - await world.ScalarAsync(pending);
        var perRun = cleaned / elapsed.Elapsed.TotalSeconds * CleanupDrain.Budget.TotalSeconds;
        output.WriteLine($"{TJob.Id}: {cleaned:N0} in {elapsed.Elapsed.TotalSeconds:N1} s, {cleaned / elapsed.Elapsed.TotalSeconds:N0} per second. "
            + $"A run of {CleanupDrain.Budget.TotalMinutes:N0} minutes cleans {perRun:N0}; {day:N0} are due ({perRun / day:N1} times).");
        Assert.True(cleaned >= sample, $"Only {cleaned} of {before} rows were cleaned.");
        Assert.True(perRun >= day, $"A run cleans {perRun:N0} rows and {day:N0} are due.");
    }

    /// <summary>Cumple la baja como la cola, con un solo aviso y su plazo, y pide que sobre: la base de producción puede ser más lenta.</summary>
    private async Task MeasureDeletionAsync(World world, Guid userId, string what)
    {
        await world.AnalyzeAsync();
        var dueUtc = World.UtcNow.AddDays(-1);
        await using (var scope = world.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var account = await services.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(row => row.Id == userId, ct);
                return account.RequestDeletion("Medición de una baja", dueUtc.AddDays(-30), 30);
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        using var notice = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        notice.CancelAfter(CleanupDrain.Budget);
        var elapsed = Stopwatch.StartNew();
        Assert.True((await DueDeletions.ConsumeAsync(world.Factory.Services,
            ProcessAccountDeletion.At(AccountDeletionStage.Account, userId, dueUtc), notice.Token)).IsSuccess);
        elapsed.Stop();

        output.WriteLine($"An account with {what} was deleted in {elapsed.Elapsed.TotalSeconds:N1} s; its notice has {CleanupDrain.Budget.TotalMinutes:N0} minutes "
            + $"({CleanupDrain.Budget / elapsed.Elapsed:N1} times).");
        await using var read = world.Factory.Services.CreateAsyncScope();
        Assert.Equal(UserStatus.Deleted, (await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .SingleAsync(row => row.Id == userId, Ct)).Status);
        Assert.True(elapsed.Elapsed < CleanupDrain.Budget / 5, $"It took {elapsed.Elapsed}.");
    }

    /// <summary>
    /// Las organizaciones y un superusuario que copia una fila hecha con el dominio, sin claves foráneas: lo que se mide es la
    /// limpieza, no el alta. Cada copia recibe un id que sale de su tabla y su número, así una tabla puede apuntar a otra.
    /// </summary>
    private sealed class World : IAsyncDisposable
    {
        internal const string OrganizationOfCopy = "(@organizations)[1 + n % cardinality(@organizations)]";

        private readonly NpgsqlConnection superuser;

        private World(ApiFactory factory, NpgsqlConnection superuser, Guid[] organizationIds) =>
            (Factory, this.superuser, OrganizationIds) = (factory, superuser, organizationIds);

        internal static DateTime UtcNow => TimeProvider.System.GetUtcNow().UtcDateTime;

        internal static string CopyId(string table) => $"md5('{table}' || n)::uuid";

        internal ApiFactory Factory { get; }

        internal Guid[] OrganizationIds { get; }

        internal Guid ChannelId { get; } = Guid.CreateVersion7();

        internal static async Task<World> StartAsync(int organizations)
        {
            var factory = new ApiFactory { BackgroundJobs = false };
            await factory.InitializeAsync();
            var tenants = Enumerable.Range(0, organizations).Select(index =>
            {
                var tenant = Tenant.CreateBusiness($"Medición {index:D4}", requiresApproval: false);
                Assert.True(tenant.Activate().IsSuccess);
                return tenant;
            }).ToArray();
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Tenants.AddRange(tenants);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }

            var superuser = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
            {
                Database = factory.DatabaseName,
            }.ConnectionString);
            await superuser.OpenAsync(Ct);
            await using (var bare = new NpgsqlCommand("SET session_replication_role = replica", superuser)) await bare.ExecuteNonQueryAsync(Ct);
            return new(factory, superuser, [.. tenants.Select(tenant => tenant.Id)]);
        }

        /// <summary>Una persona con su espacio personal, miembro de la primera organización.</summary>
        internal async Task<(Guid UserId, Guid PersonalId)> RegisterMemberAsync()
        {
            using var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            var account = await AccountJourney.RegisterAsync(Factory, client, Ct);
            await OrganizationJourney.AddActiveMemberAsync(Factory, OrganizationIds[0], account.UserId, Ct);
            return (account.UserId, await ActiveTenantAsync(client));
        }

        private static async Task<Guid> ActiveTenantAsync(HttpClient client)
        {
            using var me = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
            return me!.RootElement.GetProperty("activeTenantId").GetGuid();
        }

        /// <summary>Guarda las filas modelo en la primera organización, sin comprobar a qué apuntan.</summary>
        internal async Task SaveAsync(params object[] rows)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(OrganizationIds[0], TenantKind.Business);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var entry in rows.Select(row => db.Entry(row))) await InsertAsync(entry);
        }

        private async Task InsertAsync(EntityEntry entry)
        {
            var table = StoreObjectIdentifier.Table(entry.Metadata.GetTableName()!, entry.Metadata.GetSchema());
            var columns = entry.Metadata.GetProperties().Select(property => (Property: property, Name: property.GetColumnName(table)))
                .Where(column => column.Name is not (null or "xmin")).ToArray();
            await using var insert = new NpgsqlCommand($"""
                INSERT INTO {table.Schema}."{table.Name}" ({string.Join(", ", columns.Select(column => $"\"{column.Name}\""))})
                VALUES ({string.Join(", ", columns.Select((column, index) => $"@p{index}::{column.Property.GetColumnType()}"))})
                """, superuser);
            for (var index = 0; index < columns.Length; index++)
            {
                var (property, name) = columns[index];
                var value = name == "TenantId" ? OrganizationIds[0] : entry.Property(property).CurrentValue;
                // Un texto cifrado solo se convierte dentro de su operación, y ninguna limpieza lo abre: va con el tamaño de uno real.
                if (property.GetTypeMapping().Converter is { } converter)
                    value = property.ClrType == typeof(string) && converter.ProviderClrType == typeof(byte[])
                        ? value is null ? null : new byte[120] : converter.ConvertToProvider(value);
                insert.Parameters.AddWithValue($"p{index}", value ?? DBNull.Value);
            }

            await insert.ExecuteNonQueryAsync(Ct);
        }

        internal async Task CopyAsync(string schema, string table, Guid modelId, int copies, params (string Column, string Value)[] values)
        {
            var columns = new List<(string Name, string Type)>();
            await using (var read = new NpgsqlCommand("""
                SELECT attname::text, format_type(atttypid, atttypmod) FROM pg_attribute
                WHERE attrelid = format('%I.%I', @schema, @table)::regclass AND attnum > 0 AND NOT attisdropped AND attgenerated = ''
                ORDER BY attnum
                """, superuser))
            {
                read.Parameters.AddWithValue("schema", schema);
                read.Parameters.AddWithValue("table", table);
                await using var reader = await read.ExecuteReaderAsync(Ct);
                while (await reader.ReadAsync(Ct)) columns.Add((reader.GetString(0), reader.GetString(1)));
            }

            var given = values.ToDictionary(item => item.Column, item => item.Value, StringComparer.Ordinal);
            Assert.Empty(given.Keys.Except(columns.Select(column => column.Name), StringComparer.Ordinal));
            given.TryAdd("Id", CopyId(table));
            if (columns.Exists(column => column.Name == "TenantId")) given.TryAdd("TenantId", OrganizationOfCopy);
            await ExecuteAsync($"""
                INSERT INTO {schema}."{table}" ({string.Join(", ", columns.Select(column => $"\"{column.Name}\""))})
                SELECT {string.Join(", ", columns.Select(column => given.TryGetValue(column.Name, out var value) ? $"({value})::{column.Type}" : $"t.\"{column.Name}\""))}
                FROM {schema}."{table}" AS t CROSS JOIN generate_series(1, @rows) AS n WHERE t."Id" = '{modelId}'
                """, copies);
        }

        internal async Task ExecuteAsync(string sql, int rows)
        {
            await using var command = new NpgsqlCommand(sql, superuser) { CommandTimeout = 120 };
            command.Parameters.AddWithValue("rows", rows);
            command.Parameters.AddWithValue("organizations", OrganizationIds);
            await command.ExecuteNonQueryAsync(Ct);
        }

        internal async Task AnalyzeAsync()
        {
            await using var command = new NpgsqlCommand("ANALYZE", superuser) { CommandTimeout = 120 };
            await command.ExecuteNonQueryAsync(Ct);
        }

        internal async Task<long> ScalarAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, superuser);
            return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
        }

        public async ValueTask DisposeAsync()
        {
            await superuser.DisposeAsync();
            await Factory.DisposeAsync();
        }
    }
}
