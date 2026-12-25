using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Lo que buscan dos trabajos por reloj no crece con lo que ya terminaron. Se mira el plan real de la consulta que arma el
/// repositorio (<c>auto_explain</c> en su conexión), con miles de filas que no le tocan.
/// </summary>
public sealed class CleanupIndexPlanTests
{
    private const int Finished = 5_000;
    private static readonly DateTime NowUtc = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Una cuenta eliminada conserva la fecha de su baja: la búsqueda de cada hora no las vuelve a recorrer a todas.</summary>
    [Fact]
    public async Task The_hourly_search_for_a_due_deletion_does_not_read_the_accounts_already_deleted()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var seed = new NpgsqlCommand("""
                INSERT INTO identity."AspNetUsers" ("Id", "Status", "DeletionScheduledForUtc", "Culture", "TimeZoneId", "ProfileVersion",
                    "IsPlatformOperator", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                SELECT gen_random_uuid(), CASE WHEN series > @finished THEN 'PendingDeletion' ELSE 'Deleted' END,
                    @now - interval '90 days' + series * interval '1 minute', '', '', 0, false, false, false, false, false, 0
                FROM generate_series(1, @finished + 2) AS series
                """, connection);
            seed.Parameters.AddWithValue("finished", Finished);
            seed.Parameters.AddWithValue("now", NowUtc);
            Assert.Equal(Finished + 2, await seed.ExecuteNonQueryAsync(Ct));
            await using var analyze = new NpgsqlCommand("""ANALYZE identity."AspNetUsers" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        await using var context = await ExplainingContextAsync(isolated, plans);
        await using (var transaction = await context.Database.BeginTransactionAsync(Ct))
        {
            Assert.NotNull(await new AccountDeletionRepository(context).ClaimAsync(Guid.CreateVersion7(), NowUtc, NowUtc.AddMinutes(15), Ct));
            await transaction.CommitAsync(Ct);
        }

        AssertReads(plans, "SKIP LOCKED", "AspNetUsers", "IX_AspNetUsers_DeletionDue", largestRead: 1);
    }

    /// <summary>
    /// La página de la purga de envíos sigue su índice desde el cursor: ni ordena la cola, ni vuelve a leer lo que dejó atrás, ni
    /// recorre lo que todavía no cumplió el plazo.
    /// </summary>
    [Fact]
    public async Task A_page_of_the_outbox_purge_reads_on_from_its_cursor_and_nothing_it_left_behind()
    {
        const int page = 100;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            // La mitad vencida, un minuto entre una y otra, y la mitad que cerró hoy; todas se encolaron hace mucho.
            await using var seed = new NpgsqlCommand("""
                INSERT INTO platform."OutboxMessages" ("Id", "Channel", "EncryptedPayload", "Status", "Attempts", "CreatedAtUtc", "DiscardAfterUtc", "ClosedAtUtc")
                SELECT gen_random_uuid(), 'email', '', 'Failed', 5, @now - interval '120 days', @now - interval '119 days',
                    CASE WHEN series > @finished THEN @now ELSE @now - interval '90 days' + series * interval '1 minute' END
                FROM generate_series(1, 2 * @finished) AS series
                """, connection);
            seed.Parameters.AddWithValue("finished", Finished);
            seed.Parameters.AddWithValue("now", NowUtc);
            Assert.Equal(2 * Finished, await seed.ExecuteNonQueryAsync(Ct));
            await using var analyze = new NpgsqlCommand("""ANALYZE platform."OutboxMessages" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }

        var plans = new List<string>();
        await using var context = await ExplainingContextAsync(isolated, plans);
        var after = new RetentionCursor(NowUtc.AddDays(-90).AddMinutes(Finished - 500), Guid.Empty);
        var rows = await new OutboxRetentionRepository(context).ListExpiredBatchAsync(NowUtc.AddDays(-30), after, page, Ct);

        Assert.Equal(page, rows.Count);
        Assert.Equal(after.AtUtc, rows[0].ClosedAtUtc);
        AssertReads(plans, "OutboxMessages", "OutboxMessages", "IX_OutboxMessages_ClosedRetention", largestRead: page);
    }

    /// <summary>La tabla se lee solo por su índice, en su orden, y sin mirar más filas que las que se dicen.</summary>
    private static void AssertReads(List<string> plans, string query, string table, string index, double largestRead)
    {
        var notice = Assert.Single(plans, plan => plan.Contains(query, StringComparison.Ordinal));
        using var document = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        var nodes = Nodes(document.RootElement.GetProperty("Plan")).ToArray();
        Assert.DoesNotContain(nodes, node => node.GetProperty("Node Type").GetString() is "Sort" or "Incremental Sort");
        // El UPDATE vuelve por su clave a la fila elegida: esa lectura es de una.
        var scan = Assert.Single(nodes, node => node.TryGetProperty("Relation Name", out var relation) && relation.GetString() == table
            && node.GetProperty("Node Type").GetString() != "ModifyTable" && IndexOf(node)?.StartsWith("PK_", StringComparison.Ordinal) != true);
        Assert.Equal(index, IndexOf(scan));
        var read = scan.GetProperty("Actual Rows").GetDouble() * scan.GetProperty("Actual Loops").GetDouble()
            + (scan.TryGetProperty("Rows Removed by Filter", out var removed) ? removed.GetDouble() : 0);
        Assert.True(read <= largestRead, $"{index} miró {read} filas:\n{scan}");
    }

    private static string? IndexOf(JsonElement node) => node.TryGetProperty("Index Name", out var name) ? name.GetString() : null;

    private static IEnumerable<JsonElement> Nodes(JsonElement node)
    {
        yield return node;
        if (node.TryGetProperty("Plans", out var children))
            foreach (var child in children.EnumerateArray())
                foreach (var nested in Nodes(child))
                    yield return nested;
    }

    /// <summary>Un contexto que deja el plan de cada consulta en un aviso de su conexión; <c>auto_explain</c> lo carga el superusuario.</summary>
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
            SET auto_explain.log_format = 'json';
            SET auto_explain.log_level = 'notice';
            """, connection);
        await setup.ExecuteNonQueryAsync(Ct);
        return context;
    }
}
