using System.Diagnostics.Metrics;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// KAN-113, volumen: una difusión grande deja miles de avisos listos de una organización, y en la cola están además los de otra,
/// lo que no tiene organización, lo que espera su reintento y el historial que ya no sale (y no se borra) de cientos de
/// organizaciones. Cada reserva lee la cola en el orden de un índice y para en la primera fila que puede salir: el plan real de cada
/// consulta (<c>auto_explain</c> en la conexión que reserva, con sus parámetros) no ordena la cola ni recorre lo listo ni el
/// historial, y el reparto sigue rotando entre organizaciones, con lo que contesta primero. Como <c>FormCatalogVolumeTests</c>, pero
/// sobre la consulta que arma el store a mano, que no pasa por EF.
/// </summary>
public sealed class OutboxClaimVolumeTests
{
    private const string Channel = "volume";
    private const int Broadcast = 5_000;
    private const int Small = 3;
    private const int IdleOrganizations = 400;
    private const int HistoryEach = 25;
    private const int History = 2_000;
    private const int Waiting = 200;
    private const int Claims = 20;
    private const int LargestRead = 20;
    private const int LargestPages = 60;
    private const string RotationIndex = "IX_OutboxMessages_Rotation";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Each_claim_reads_the_queue_in_index_order_and_keeps_rotating_with_thousands_of_ready_notices()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        // Una que difunde, cientos sin nada que les toque (solo historial; una, además, con reintentos) y una chica después.
        var tenants = Enumerable.Range(0, IdleOrganizations + 2).Select(_ => Guid.CreateVersion7()).Order().ToArray();
        var (large, idle, small) = (tenants[0], tenants[1..^1], tenants[^1]);
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await SeedAsync(connection, [large], Broadcast, OutboxPriority.Notice, Row.Ready, "large");
            await SeedAsync(connection, [.. idle.Select(id => (Guid?)id)], HistoryEach, OutboxPriority.Notice, Row.History, "idle-history");
            await SeedAsync(connection, [idle[0]], Waiting, OutboxPriority.Notice, Row.Waiting, "idle-waiting");
            await SeedAsync(connection, [small], Small, OutboxPriority.Notice, Row.Ready, "small");
            await SeedAsync(connection, [null], Small, OutboxPriority.Notice, Row.Ready, "shared");
            await SeedAsync(connection, [null], History, OutboxPriority.Notice, Row.History, "shared-history");
            // Lo que contesta: una respuesta de la organización que difunde y un código de ingreso, sin organización.
            await SeedAsync(connection, [large], 1, OutboxPriority.Reply, Row.Ready, "large-reply");
            await SeedAsync(connection, [null], 1, OutboxPriority.Reply, Row.Ready, "login-code");
            await using var analyze = new NpgsqlCommand("""ANALYZE platform."OutboxMessages" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        var turns = new List<(OutboxPriority Priority, Guid? TenantId)>();
        using var meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using (var context = await ExplainingContextAsync(isolated, plans))
        {
            var store = new OutboxDispatchStore(context, _clock, Options.Create(new OutboxOptions()), new NoAfterCommit(),
                new OutboxMetrics(meters.GetRequiredService<IMeterFactory>()), new OutboxFairnessCursor());
            for (var index = 0; index < Claims; index++)
            {
                var claim = await InTransactionAsync(context, () => store.ClaimNextAsync([Channel], Ct));
                Assert.NotNull(claim);
                var claimed = await context.OutboxMessages.AsNoTracking().SingleAsync(value => value.Id == claim.MessageId, Ct);
                turns.Add((claimed.Priority, claimed.TenantId));
                // Como el despacho: sale y deja de estar en la cola.
                await InTransactionAsync(context, () => store.CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), Ct));
            }
        }

        var claims = plans.Where(plan => plan.Contains("SKIP LOCKED", StringComparison.Ordinal)).ToArray();
        Assert.True(claims.Length >= Claims, $"No se vio el plan de cada reserva: {claims.Length} de {Claims}.");
        foreach (var plan in claims) AssertBounded(plan);

        // Lo que contesta primero (rotando entre la organización y el turno sin organización), y después los avisos: la grande,
        // la chica y lo que no tiene organización, por turnos, hasta que solo queda la difusión.
        Assert.Equal<(OutboxPriority, Guid?)>([(OutboxPriority.Reply, large), (OutboxPriority.Reply, null)], turns.Take(2));
        Assert.Equal(Enumerable.Repeat<Guid?[]>([large, small, null], Small).SelectMany(round => round)
            .Concat(Enumerable.Repeat<Guid?>(large, Claims - 2 - (Small * 3))), turns.Skip(2).Select(turn => turn.TenantId));
        Assert.All(turns.Skip(2), turn => Assert.Equal(OutboxPriority.Notice, turn.Priority));
    }

    private enum Row
    {
        /// <summary>Le toca salir.</summary>
        Ready,

        /// <summary>Espera su reintento.</summary>
        Waiting,

        /// <summary>Ya no sale: agotó sus intentos y queda en la tabla con su motivo.</summary>
        History,
    }

    /// <summary>
    /// Ninguna reserva ordena la cola ni la recorre: lee la tabla por el índice de los turnos, en su orden, y no mira más que unas
    /// pocas filas (las que pasan la condición del índice, salgan o no) ni más que unas pocas páginas (el historial, que el índice
    /// no guarda, no se recorre) para dar la que sigue.
    /// </summary>
    private static void AssertBounded(string notice)
    {
        using var document = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        var root = document.RootElement.GetProperty("Plan");
        var query = document.RootElement.GetProperty("Query Text").GetString();
        var sort = Nodes(root).FirstOrDefault(node => node.GetProperty("Node Type").GetString() is "Sort" or "Incremental Sort");
        Assert.True(sort.ValueKind == JsonValueKind.Undefined, $"La reserva ordena la cola:\n{sort}\n{query}");
        foreach (var scan in Nodes(root).Where(node => node.TryGetProperty("Alias", out var alias) && alias.GetString() == "m"))
        {
            Assert.True(scan.GetProperty("Node Type").GetString() == "Index Scan"
                && scan.GetProperty("Index Name").GetString() == RotationIndex, $"La reserva no lee la cola por {RotationIndex}:\n{scan}");
            var read = scan.GetProperty("Actual Rows").GetDouble() * scan.GetProperty("Actual Loops").GetDouble()
                + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0);
            Assert.True(read <= LargestRead, $"La reserva mira {read} filas para dar una:\n{scan}");
            var pages = scan.GetProperty("Shared Hit Blocks").GetInt64() + scan.GetProperty("Shared Read Blocks").GetInt64();
            Assert.True(pages <= LargestPages, $"La reserva lee {pages} páginas para dar una:\n{scan}");
        }
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement node)
    {
        yield return node;
        if (node.TryGetProperty("Plans", out var children))
            foreach (var child in children.EnumerateArray())
                foreach (var nested in Nodes(child))
                    yield return nested;
    }

    /// <summary>
    /// Una base que reserva como la de la Api y además deja el plan real de cada consulta que corre (<c>auto_explain</c>, que
    /// carga el superusuario del contenedor) en un aviso de la misma conexión.
    /// </summary>
    private static async Task<ApplicationDbContext> ExplainingContextAsync(ApiFactory isolated, List<string> plans)
    {
        var superuser = new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = "appdb" }.ConnectionString;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(superuser);
        options.UseOpenIddict<Guid>();
        var context = new ApplicationDbContext(options.Options, new TenantContext());
        await context.Database.OpenConnectionAsync(Ct);
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        connection.Notice += (_, received) => plans.Add(received.Notice.MessageText);
        await using var setup = new NpgsqlCommand("""
            LOAD 'auto_explain';
            SET auto_explain.log_min_duration = 0;
            SET auto_explain.log_analyze = on;
            SET auto_explain.log_timing = off;
            SET auto_explain.log_buffers = on;
            SET auto_explain.log_format = 'json';
            SET auto_explain.log_level = 'notice';
            """, connection);
        await setup.ExecuteNonQueryAsync(Ct);
        return context;
    }

    /// <summary>Como la unidad de trabajo: una transacción por fase, que guarda lo que cambió y confirma.</summary>
    private static async Task<T> InTransactionAsync<T>(ApplicationDbContext context, Func<Task<T>> work)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        var result = await work();
        await context.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return result;
    }

    /// <summary>
    /// <paramref name="count"/> filas de cada organización (o sin ella, <see langword="null"/>) en el canal propio de la prueba, cada
    /// una a otro destino: una difusión no espera detrás de nada. Las listas salen en orden de creación, la más vieja hace dos horas.
    /// </summary>
    private async Task SeedAsync(NpgsqlConnection connection, Guid?[] tenants, int count, OutboxPriority priority, Row row, string prefix)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        await using var command = new NpgsqlCommand("""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "NextAttemptAtUtc", "OrderingKey", "Priority", "TenantId", "LastErrorCode")
            SELECT gen_random_uuid(), @channel, CASE WHEN @history THEN '' ELSE 'cipher' END, CASE WHEN @history THEN 'Failed' ELSE 'Pending' END,
                CASE WHEN @history THEN 5 ELSE 0 END, @start + g * interval '1 millisecond',
                CASE WHEN @history THEN NULL WHEN @waiting THEN @later ELSE @start + g * interval '1 millisecond' END,
                encode(sha256(convert_to(@prefix || coalesce(t.id::text, '') || g, 'UTF8')), 'hex'), @priority, t.id,
                CASE WHEN @history THEN 'Test.Transport.Rejected' END
            FROM unnest(@tenants) AS t(id), generate_series(1, @count) AS g
            """, connection);
        command.Parameters.AddWithValue("channel", Channel);
        command.Parameters.AddWithValue("history", row == Row.History);
        command.Parameters.AddWithValue("waiting", row == Row.Waiting);
        command.Parameters.AddWithValue("start", nowUtc.AddHours(-2));
        command.Parameters.AddWithValue("later", nowUtc.AddHours(1));
        command.Parameters.AddWithValue("prefix", prefix);
        command.Parameters.AddWithValue("priority", (short)priority);
        command.Parameters.AddWithValue("tenants", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid, tenants);
        command.Parameters.AddWithValue("count", count);
        Assert.Equal(count * tenants.Length, await command.ExecuteNonQueryAsync(Ct));
    }

    private sealed class NoAfterCommit : IAfterCommit
    {
        public void Add(Action action) { }
    }
}
