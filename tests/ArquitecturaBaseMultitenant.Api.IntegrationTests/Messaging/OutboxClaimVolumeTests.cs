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
/// sobre la consulta que arma el store a mano, que no pasa por EF. La cota no vale para lo listo que no puede salir, que la lectura
/// filtra de a una fila: la segunda prueba mide ese costo conocido (ADR 0066 §6).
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
    private const int Stuck = 1_000;
    private const int StuckClaims = 5;

    /// <summary>
    /// El costo conocido de lo trabado: cada fila que la lectura filtra cuesta la de la tabla y la búsqueda de lo anterior de su
    /// chat en <c>IX_OutboxMessages_OrderingStillToGo</c>, unas cuatro páginas (con mil, cada reserva midió 1.001 filas y 4.039 páginas).
    /// </summary>
    private const int StuckPages = (5 * Stuck) + LargestPages;
    private const string RotationIndex = "IX_OutboxMessages_Rotation";
    private const string OrderingIndex = "IX_OutboxMessages_OrderingStillToGo";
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
        var turns = await DispatchAsync(isolated, plans, Claims);
        Assert.Equal(Claims, turns.Count);

        var claims = ClaimPlans(plans, Claims);
        foreach (var plan in claims) AssertBounded(plan, LargestRead, LargestPages);

        // Lo que contesta primero (rotando entre la organización y el turno sin organización), y después los avisos: la grande,
        // la chica y lo que no tiene organización, por turnos, hasta que solo queda la difusión.
        Assert.Equal<(OutboxPriority, Guid?)>([(OutboxPriority.Reply, large), (OutboxPriority.Reply, null)], turns.Take(2));
        Assert.Equal(Enumerable.Repeat<Guid?[]>([large, small, null], Small).SelectMany(round => round)
            .Concat(Enumerable.Repeat<Guid?>(large, Claims - 2 - (Small * 3))), turns.Skip(2).Select(turn => turn.TenantId));
        Assert.All(turns.Skip(2), turn => Assert.Equal(OutboxPriority.Notice, turn.Priority));
    }

    /// <summary>
    /// El costo conocido, que la cota de la primera prueba no cubre: lo listo que no puede salir la lectura lo filtra de a una
    /// fila. El primero de un chat espera su reintento y mil listos del mismo chat esperan detrás: nada de ese chat sale fuera de
    /// orden, la difusión de otra organización sigue saliendo, y cada reserva que pasa por la organización trabada mira sus mil
    /// filas antes de seguir. Crece con lo trabado de un turno, no con la cola: los miles de avisos listos de la otra no se leen.
    /// No es una regresión (antes cada reserva leía y ordenaba toda la cola lista). La cota documenta ese costo y no lo esconde:
    /// si una mejora lo baja, se ajustan esta prueba y la ADR 0066 §6.
    /// </summary>
    [Fact]
    public async Task A_chat_waiting_its_retry_costs_each_claim_its_ready_rows_and_not_the_queue()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var tenants = Enumerable.Range(0, 2).Select(_ => Guid.CreateVersion7()).Order().ToArray();
        var (stuck, other) = (tenants[0], tenants[1]);
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            // El primero del chat, creado antes, espera su reintento; los mil que siguen, del mismo chat, ya están listos.
            await SeedAsync(connection, [stuck], 1, OutboxPriority.Notice, Row.Waiting, "stuck-first", chat: "stuck-chat",
                age: TimeSpan.FromHours(3));
            await SeedAsync(connection, [stuck], Stuck, OutboxPriority.Notice, Row.Ready, "stuck", chat: "stuck-chat");
            await SeedAsync(connection, [other], Broadcast, OutboxPriority.Notice, Row.Ready, "other");
            await using var analyze = new NpgsqlCommand("""ANALYZE platform."OutboxMessages" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        var turns = await DispatchAsync(isolated, plans, StuckClaims);

        Assert.Equal(Enumerable.Repeat<(OutboxPriority, Guid?)>((OutboxPriority.Notice, other), StuckClaims), turns);
        var reads = ClaimPlans(plans, StuckClaims).Select(plan => AssertBounded(plan, Stuck + LargestRead, StuckPages)).ToArray();
        // Lo trabado se lee: si no, la prueba no estaría midiendo el caso.
        Assert.Contains(reads, read => read.Rows >= Stuck);
    }

    /// <summary>
    /// KAN-185: un mismo destino (<c>OrderingKey</c>) acumula miles de filas en historial fallido definitivo
    /// (<c>Status = 'Failed', NextAttemptAtUtc IS NULL</c>). Como <c>IX_OutboxMessages_OrderingStillToGo</c> excluye lo que ya no sale,
    /// la comprobación de orden anterior (<c>e</c>) no recorre ese historial.
    /// </summary>
    [Fact]
    public async Task Ordering_lookup_skips_thousands_of_terminal_failed_rows_for_the_same_destination()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var tenant = Guid.CreateVersion7();
        const int readyCount = 5;
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await SeedAsync(connection, [tenant], Broadcast, OutboxPriority.Notice, Row.History, "failed-history",
                chat: "heavy-failed-chat", age: TimeSpan.FromHours(3));
            await SeedAsync(connection, [tenant], readyCount, OutboxPriority.Notice, Row.Ready, "failed-ready",
                chat: "heavy-failed-chat", age: TimeSpan.FromHours(1));
            await using var analyze = new NpgsqlCommand("""ANALYZE platform."OutboxMessages" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        var turns = await DispatchAsync(isolated, plans, readyCount);
        Assert.Equal(Enumerable.Repeat<(OutboxPriority, Guid?)>((OutboxPriority.Notice, tenant), readyCount), turns);

        var claims = ClaimPlans(plans, readyCount);
        var orderingChecks = 0;
        foreach (var plan in claims)
        {
            AssertBounded(plan, LargestRead, LargestPages);
            using var document = JsonDocument.Parse(plan[plan.IndexOf('{', StringComparison.Ordinal)..]);
            var root = document.RootElement.GetProperty("Plan");
            foreach (var scan in Nodes(root).Where(node =>
                node.TryGetProperty("Alias", out var alias) && alias.GetString() == "e"
                && node.GetProperty("Actual Loops").GetDouble() > 0))
            {
                orderingChecks++;
                Assert.True(scan.GetProperty("Node Type").GetString() is "Index Scan" or "Index Only Scan",
                    $"La subconsulta de orden no usa índice:\n{scan}");
                Assert.Equal(OrderingIndex, scan.GetProperty("Index Name").GetString());
                var read = scan.GetProperty("Actual Rows").GetDouble() * scan.GetProperty("Actual Loops").GetDouble()
                    + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0);
                Assert.True(read <= 1, $"{OrderingIndex} recorrió {read} filas del historial fallido:\n{scan}");
                var pages = scan.GetProperty("Shared Hit Blocks").GetInt64() + scan.GetProperty("Shared Read Blocks").GetInt64();
                Assert.True(pages <= LargestPages, $"{OrderingIndex} leyó {pages} páginas del historial fallido:\n{scan}");
            }
        }
        Assert.True(orderingChecks >= readyCount, $"Se esperaban al menos {readyCount} búsquedas en {OrderingIndex}, hubo {orderingChecks}.");
    }

    /// <summary>
    /// KAN-108: el despacho se despierta cuando vence lo próximo. Cada copia pregunta eso en cada vuelta (cada segundo durante una
    /// difusión), así que la consulta es una sonda de <c>IX_OutboxMessages_Status_NextAttemptAtUtc_Id</c> por estado: con miles
    /// de avisos listos, lo que espera su reintento y el historial, no ordena la cola ni la recorre, y lo ya vencido no cuenta.
    /// </summary>
    [Fact]
    public async Task The_next_due_lookup_probes_the_index_and_does_not_read_the_queue()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var tenant = Guid.CreateVersion7();
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await SeedAsync(connection, [tenant], Broadcast, OutboxPriority.Notice, Row.Ready, "ready");
            await SeedAsync(connection, [tenant], Waiting, OutboxPriority.Notice, Row.Waiting, "waiting");
            await SeedAsync(connection, [null], History, OutboxPriority.Notice, Row.History, "history");
            await using var analyze = new NpgsqlCommand("""ANALYZE platform."OutboxMessages" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        using var meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using var context = await ExplainingContextAsync(isolated, plans);
        var store = new OutboxDispatchStore(context, _clock, Options.Create(new OutboxOptions()), new NoAfterCommit(),
            new OutboxMetrics(meters.GetRequiredService<IMeterFactory>()), new OutboxFairnessCursor());

        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var next = await store.FindNextDueAtUtcAsync([Channel], nowUtc, Ct);

        Assert.Equal(nowUtc.AddHours(1), next);
        // Lo que venció mientras la vuelta drenaba (después de su comienzo) sí cuenta: el último listo, a las 10:00:05.
        var drainStartedUtc = nowUtc.AddHours(-2).AddMilliseconds(Broadcast - 1);
        Assert.Equal(nowUtc.AddHours(-2).AddMilliseconds(Broadcast), await store.FindNextDueAtUtcAsync([Channel], drainStartedUtc, Ct));
        // El plan de la primera consulta, la del despertador después de una vuelta que no dejó nada vencido.
        var notice = plans.First(plan => plan.Contains("LEAST(", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        var nodes = Nodes(document.RootElement.GetProperty("Plan")).ToArray();
        Assert.DoesNotContain(nodes, node => node.GetProperty("Node Type").GetString() is "Sort" or "Incremental Sort" or "Seq Scan");
        // Una sonda por estado: p (pendientes) y f (fallidos que esperan su reintento).
        Assert.Contains(nodes, node => node.TryGetProperty("Index Name", out var index)
            && index.GetString() == "IX_OutboxMessages_ActiveLease");
        var scans = nodes.Where(node => node.TryGetProperty("Alias", out var alias) && alias.GetString() is "p" or "f").ToArray();
        Assert.Equal(2, scans.Length);
        Assert.All(scans, scan =>
        {
            Assert.Equal("IX_OutboxMessages_Status_NextAttemptAtUtc_Id", scan.GetProperty("Index Name").GetString());
            var read = scan.GetProperty("Actual Rows").GetDouble() * scan.GetProperty("Actual Loops").GetDouble()
                + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0);
            Assert.True(read <= 1, $"El despertador mira {read} filas:\n{scan}");
        });
    }

    /// <summary>
    /// Reserva como el despacho, con el plan real de cada consulta en <paramref name="plans"/>: lo que sale deja de estar en la
    /// cola. Para en la primera reserva que no da nada y devuelve de qué prioridad y organización era cada una.
    /// </summary>
    private async Task<List<(OutboxPriority Priority, Guid? TenantId)>> DispatchAsync(ApiFactory isolated, List<string> plans, int claims)
    {
        var turns = new List<(OutboxPriority Priority, Guid? TenantId)>();
        using var meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await using var context = await ExplainingContextAsync(isolated, plans);
        var store = new OutboxDispatchStore(context, _clock, Options.Create(new OutboxOptions()), new NoAfterCommit(),
            new OutboxMetrics(meters.GetRequiredService<IMeterFactory>()), new OutboxFairnessCursor());
        for (var index = 0; index < claims; index++)
        {
            if (await InTransactionAsync(context, () => store.ClaimNextAsync([Channel], Ct)) is not { } claim) break;
            var claimed = await context.OutboxMessages.AsNoTracking().SingleAsync(value => value.Id == claim.MessageId, Ct);
            turns.Add((claimed.Priority, claimed.TenantId));
            await InTransactionAsync(context, () => store.CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), Ct));
        }
        return turns;
    }

    private static string[] ClaimPlans(List<string> plans, int claims)
    {
        var found = plans.Where(plan => plan.Contains("SKIP LOCKED", StringComparison.Ordinal)).ToArray();
        Assert.True(found.Length >= claims, $"No se vio el plan de cada reserva: {found.Length} de {claims}.");
        return found;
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
    /// Ninguna reserva ordena la cola ni la recorre: todas leen la tabla por <see cref="RotationIndex"/> en su orden y no miran
    /// más que <paramref name="largestRead"/> filas (las que pasan la condición del índice, salgan o no) ni más que
    /// <paramref name="largestPages"/> páginas (el historial, que el índice no guarda, no se recorre) para dar la que sigue.
    /// Devuelve lo que más miró y leyó una lectura de la reserva.
    /// </summary>
    private static (double Rows, long Pages) AssertBounded(string notice, double largestRead, long largestPages)
    {
        using var document = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        var root = document.RootElement.GetProperty("Plan");
        var query = document.RootElement.GetProperty("Query Text").GetString();
        var sort = Nodes(root).FirstOrDefault(node => node.GetProperty("Node Type").GetString() is "Sort" or "Incremental Sort"
            && node.GetProperty("Actual Rows").GetDouble() > 0);
        Assert.True(sort.ValueKind == JsonValueKind.Undefined, $"La reserva ordena la cola:\n{sort}\n{query}");
        var most = (Rows: 0d, Pages: 0L);
        foreach (var scan in Nodes(root).Where(node => node.TryGetProperty("Alias", out var alias) && alias.GetString() == "m"))
        {
            var read = scan.GetProperty("Actual Rows").GetDouble() * scan.GetProperty("Actual Loops").GetDouble()
                + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0);
            Assert.True(scan.GetProperty("Node Type").GetString() == "Index Scan"
                && scan.GetProperty("Index Name").GetString() == RotationIndex, $"La reserva no lee la cola por {RotationIndex}:\n{scan}");
            Assert.True(read <= largestRead, $"La reserva mira {read} filas para dar una:\n{scan}");
            var pages = scan.GetProperty("Shared Hit Blocks").GetInt64() + scan.GetProperty("Shared Read Blocks").GetInt64();
            Assert.True(pages <= largestPages, $"La reserva lee {pages} páginas para dar una:\n{scan}");
            most = (Math.Max(most.Rows, read), Math.Max(most.Pages, pages));
        }
        return most;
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
        var superuser = new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString;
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
    /// una a otro destino (una difusión no espera detrás de nada) o todas al mismo <paramref name="chat"/>. Las listas salen en orden
    /// de creación, la más vieja hace <paramref name="age"/> (dos horas, si no se dice).
    /// </summary>
    private async Task SeedAsync(NpgsqlConnection connection, Guid?[] tenants, int count, OutboxPriority priority, Row row, string prefix,
        string? chat = null, TimeSpan? age = null)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        await using var command = new NpgsqlCommand("""
            INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "NextAttemptAtUtc", "OrderingKey", "Priority", "TenantId", "LastErrorCode")
            SELECT gen_random_uuid(), @channel, CASE WHEN @history THEN '' ELSE 'cipher' END, CASE WHEN @history THEN 'Failed' ELSE 'Pending' END,
                CASE WHEN @history THEN 5 ELSE 0 END, @start + g * interval '1 millisecond',
                CASE WHEN @history THEN NULL WHEN @waiting THEN @later ELSE @start + g * interval '1 millisecond' END,
                encode(sha256(convert_to(coalesce(@chat, @prefix || coalesce(t.id::text, '') || g), 'UTF8')), 'hex'), @priority, t.id,
                CASE WHEN @history THEN 'Test.Transport.Rejected' END
            FROM unnest(@tenants) AS t(id), generate_series(1, @count) AS g
            """, connection);
        command.Parameters.AddWithValue("channel", Channel);
        command.Parameters.AddWithValue("history", row == Row.History);
        command.Parameters.AddWithValue("waiting", row == Row.Waiting);
        command.Parameters.AddWithValue("chat", NpgsqlTypes.NpgsqlDbType.Text, (object?)chat ?? DBNull.Value);
        command.Parameters.AddWithValue("start", nowUtc - (age ?? TimeSpan.FromHours(2)));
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
        public void Add(Func<CancellationToken, Task> action) { }
    }
}
