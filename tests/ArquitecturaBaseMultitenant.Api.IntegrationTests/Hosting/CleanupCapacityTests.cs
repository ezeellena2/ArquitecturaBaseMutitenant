using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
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
/// espaciar un trabajo. Siembra una muestra, la limpia en una corrida y proyecta a los cinco minutos que tiene cada una.
/// </summary>
public sealed class CleanupCapacityTests(ITestOutputHelper output)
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

    /// <summary>Mil organizaciones que mandan cien formularios por día sin que nadie los conteste, con cien mil mensajes ya procesados al lado.</summary>
    [Fact(Explicit = true)]
    public Task Flow_offers_of_a_day_fit_in_one_run() => MeasureAsync<WhatsAppFlowSessionCleanupJob>(100_000, 20_000,
        """SELECT count(*) FROM tenant."WhatsAppFlowSessions" WHERE "ProtectedOffer" IS NOT NULL OR "ProtectedLocation" IS NOT NULL""", async world =>
        {
            var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
            var sentAtUtc = World.UtcNow.AddHours(-30);
            var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
            var chat = WhatsAppChat.ForCustomer(world.ChannelId, phone, customer.Id, sentAtUtc);
            var binding = WhatsAppFlowDeprecationTests.PublishedBinding("waba-medicion", "991100", sentAtUtc);
            var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, Guid.CreateVersion7(), binding.VersionId, 1, binding.Id,
                "Relevamiento", "es-AR", new string('a', 64), sentAtUtc, World.UtcNow.AddHours(-6), new string('o', 400), new string('b', 64));
            await world.SaveAsync(customer, chat, binding, session);
            await world.CopyAsync("tenant", "WhatsAppChats", chat.Id, 20_000, ("WaId", "'549' || (1100000000 + n)"),
                ("CustomerId", "gen_random_uuid()"));
            await world.CopyAsync("tenant", "WhatsAppFlowSessions", session.Id, 20_000, ("ConversationId", World.CopyId("WhatsAppChats")),
                ("TokenHash", "md5(n::text) || md5('token' || n)"), ("ExpiresAtUtc", "t.\"ExpiresAtUtc\" - n * interval '1 second'"));
            var message = WhatsAppMessage.Create("medicion", "wamid-medicion", WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound,
                WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, sentAtUtc, sentAtUtc, channelId: world.ChannelId);
            await world.SaveAsync(message);
            await world.CopyAsync("identity", "WhatsAppMessages", message.Id, 100_000, ("Wamid", "'wamid-' || n"),
                ("ProcessedAtUtc", "now()"), ("NextAttemptAtUtc", "NULL::timestamptz"));
        });

    /// <summary>Mil organizaciones con cincuenta documentos por día que nadie carga: vencen veinticinco y se borran veinticinco.</summary>
    [Fact(Explicit = true)]
    public Task Form_documents_of_a_day_fit_in_one_run() => MeasureAsync<FormDocumentRetentionJob>(50_000, 5_000,
        """
        SELECT count(*) FROM tenant."FormDocuments" WHERE "State" = 'Proposed' OR "State" = 'Discarded' AND "DiscardReason" = 'Manual'
        """, async world =>
        {
            var receivedAtUtc = World.UtcNow.AddDays(-120);
            var file = StoredFile.Create(new StoredFileData("whatsapp:chat", Guid.NewGuid().ToString("N"), null, "origen.pdf", "application/pdf",
                10, new string('a', 64), null, null), receivedAtUtc);
            var document = FormDocument.Receive(file.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), FormDocumentInbox.Internal, Guid.CreateVersion7(),
                null, receivedAtUtc);
            var link = StoredFileLink.Create(file.Id, FormDocument.FileUse, document.Id);
            await world.SaveAsync(file, document, link);
            await world.CopyAsync("tenant", "StoredFiles", file.Id, 5_000, ("StorageKey", "md5('objeto' || n)"));
            await world.CopyAsync("tenant", "FormDocuments", document.Id, 5_000, ("FileId", World.CopyId("StoredFiles")), ("SourceMessageId", "gen_random_uuid()"),
                ("State", "CASE WHEN n % 2 = 0 THEN 'Proposed' ELSE 'Discarded' END"), ("DiscardReason", "CASE WHEN n % 2 = 0 THEN NULL ELSE 'Manual' END"),
                ("ExpiresAtUtc", "CASE WHEN n % 2 = 0 THEN now() - interval '1 day' END"),
                ("DeleteAtUtc", "CASE WHEN n % 2 = 1 THEN now() - interval '1 day' END"));
            await world.CopyAsync("tenant", "StoredFileLinks", link.Id, 5_000, ("FileId", World.CopyId("StoredFiles")),
                ("ResourceId", World.CopyId("FormDocuments")));
        });

    /// <summary>
    /// Diez mil personas con cuarenta consultas repartidas en ocho horas, con diez kilobytes de respuesta, y una pasada por hora. Cada
    /// persona consulta en su propio espacio: son cinco copias por organización, el reparto que menos junta en cada transacción.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Assistant_copies_of_an_hour_fit_in_one_run() => MeasureAsync<AssistantSnapshotRetentionJob>(50_000, 5_000,
        """SELECT count(*) FROM platform."AssistantSnapshotRetentionIndices" """, async world =>
        {
            var createdAtUtc = World.UtcNow.AddHours(-25);
            var operation = AssistantDurableOperation.Create(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), new string('a', 64),
                "/api/medicion", Guid.CreateVersion7(), "assistant.quick", 200, null, """{"texto":"medición"}""", "fixture", createdAtUtc);
            var index = AssistantSnapshotRetentionIndex.Create(operation.Id, world.OrganizationIds[0], createdAtUtc);
            await world.SaveAsync(operation, index);
            await world.CopyAsync("tenant", "AssistantDurableOperations", operation.Id, 5_000, ("OwnerUserId", "gen_random_uuid()"),
                ("Key", "gen_random_uuid()"),
                // Un texto que no se comprime: ocupa lo mismo en el disco.
                ("SnapshotJson", "'{\"texto\":\"' || (SELECT string_agg(md5(n || '-' || part), '') FROM generate_series(1, 312) AS part) || '\"}'"));
            await world.CopyAsync("platform", "AssistantSnapshotRetentionIndices", index.Id, 5_000,
                ("OperationId", World.CopyId("AssistantDurableOperations")), ("ScopeTenantId", World.OrganizationOfCopy));
        }, organizations: 1_000);

    /// <summary>
    /// Diez mil personas que empiezan dos conversaciones por día en su propio espacio, con dos consultas cada una. Son dos por dueño: el
    /// reparto en el que más pesa abrir cada alcance.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Assistant_conversations_of_a_day_fit_in_one_run() => MeasureAsync<AssistantRetentionJob>(20_000, 4_000,
        """SELECT count(*) FROM tenant."AssistantConversations" """, async world =>
        {
            const string Number = "(1 + (n - 1) % 4000)";
            (string, string)[] owned =
            [
                ("ConversationId", $"md5('AssistantConversations' || {Number})::uuid"),
                ("TenantId", $"(@organizations)[1 + {Number} % cardinality(@organizations)]"),
            ];
            var createdAtUtc = World.UtcNow.AddDays(-31);
            var conversation = AssistantConversation.Create(Guid.CreateVersion7(), Access.Business, createdAtUtc);
            var message = AssistantMessage.Create(conversation.Id, "User", "Complete", "medición", createdAtUtc);
            var operation = AssistantDurableOperation.Create(conversation.OwnerUserId, Access.Business, Guid.CreateVersion7(), new string('a', 64),
                "/api/medicion", conversation.Id, "assistant.quick", 200, null, """{"texto":"medición"}""", "fixture", createdAtUtc);
            await world.SaveAsync(conversation, conversation.Activity, message, operation);
            await world.CopyAsync("tenant", "AssistantConversations", conversation.Id, 4_000, ("OwnerUserId", World.CopyId("Owner")));
            await world.CopyAsync("tenant", "AssistantConversationActivities", conversation.Id, 4_000, ("Id", World.CopyId("AssistantConversations")),
                ("OwnerUserId", World.CopyId("Owner")));
            await world.CopyAsync("tenant", "AssistantMessages", message.Id, 16_000, owned);
            await world.CopyAsync("tenant", "AssistantDurableOperations", operation.Id, 12_000,
                [.. owned, ("OwnerUserId", $"md5('Owner' || {Number})::uuid"), ("Key", "gen_random_uuid()")]);
        }, organizations: 2_000);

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
