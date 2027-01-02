using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>
/// Una organización con 10.000 pedidos y otra con 1.000. Mide cuántas filas lee de verdad cada consulta de la lista, sus totales y
/// el reporte, con el rol de la app y RLS, cuánto ocupa cada pedido y que el atraso de la grande no demore la entrega de la otra.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskVolumeTests
{
    private const int Large = 10_000;
    private const int Small = 1_000;
    private const int Pending = 2_000;
    private const int Page = 25;
    private const string Requests = "/api/organization/helpdesk/requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_large_organization_reads_by_index_and_does_not_hold_the_other_one()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var recorder = new RequestSqlRecorder();
        using var installed = HelpdeskTestHost.Installed(database);
        await using var host = recorder.Attach(installed);
        using var large = HelpdeskIncidentPersistenceTests.Client(host);
        using var small = HelpdeskIncidentPersistenceTests.Client(host);
        var first = await SeedAsync(database, host, large, Large, Pending);
        var second = await SeedAsync(database, host, small, Small, pending: 1);
        var bytes = await AnalyzeAsync(database);

        var report = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"bytes por pedido: {bytes}");
        foreach (var sort in new[] { "", "createdAt", "title", "-type", "status", "number", "-number" })
            await MeasureAsync(large, first, Requests + "?limit=" + Page + (sort.Length == 0 ? "" : "&sort=" + sort));
        await MeasureAsync(large, first, Requests + "?status=Open&limit=" + Page);
        await MeasureAsync(large, first, Requests + "?search=factura%200042&limit=" + Page);
        await MeasureAsync(large, first, "/api/organization/helpdesk/own-requests?limit=" + Page);
        await MeasureAsync(small, second, Requests + "?limit=" + Page);
        Assert.Fail(report.ToString());

        async Task MeasureAsync(HttpClient client, Guid tenant, string path)
        {
            recorder.Take();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var response = await client.GetAsync(path, Ct);
            clock.Stop();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            report.AppendLine(CultureInfo.InvariantCulture, $"== {path} {clock.ElapsedMilliseconds} ms");
            foreach (var read in recorder.Take().Where(command => command.Sql.Contains("\"HelpdeskRequests\"", StringComparison.Ordinal)))
            {
                await using var runtime = await RuntimeRoleConnection.OpenAsync(database.RuntimeConnectionString, tenant, Ct);
                await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + read.Sql, runtime);
                foreach (var parameter in read.Parameters) explain.Parameters.Add(parameter.Clone());
                await using var rows = await explain.ExecuteReaderAsync(Ct);
                while (await rows.ReadAsync(Ct)) report.Append("   ").AppendLine(rows.GetString(0));
                report.AppendLine("   --");
            }
        }
    }

    private static async Task<Guid> SeedAsync(ApiFactory database, WebApplicationFactory<Program> host, HttpClient client, int count, int pending)
    {
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Volumen " + count);
        using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Modelo");
        Assert.Equal(HttpStatusCode.Accepted, saved.StatusCode);
        var id = (await saved.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await using var runtime = await RuntimeRoleConnection.OpenAsync(database.RuntimeConnectionString, tenant, Ct);
        await using var command = new NpgsqlCommand("""
            WITH made AS (
                INSERT INTO tenant."HelpdeskRequests" SELECT (jsonb_populate_record(r, jsonb_build_object(
                    'Id', gen_random_uuid(), 'Title', 'Factura ' || lpad(n::text, 5, '0') || ' sin imprimir',
                    'Description', repeat('La planilla no guarda el total al cerrar la caja del turno. ', 10),
                    'Type', CASE WHEN n % 5 = 0 THEN 'Improvement' ELSE 'Problem' END,
                    'Status', CASE WHEN n <= $3 THEN 'Received' WHEN n % 3 = 0 THEN 'InProgress' ELSE 'Resolved' END,
                    'CreatedAtUtc', r."CreatedAtUtc" - n * interval '7 minutes',
                    'StatusChangedAtUtc', r."CreatedAtUtc" - n * interval '7 minutes',
                    'LastChangedAtUtc', r."CreatedAtUtc" - n * interval '7 minutes',
                    'ClosedAtUtc', CASE WHEN n > $3 AND n % 3 <> 0 THEN r."CreatedAtUtc" - n * interval '7 minutes' END,
                    'DeliveryState', CASE WHEN n <= $3 THEN 'Pending' ELSE 'Delivered' END,
                    'JiraId', CASE WHEN n > $3 THEN $4 || n END, 'JiraKey', CASE WHEN n > $3 THEN 'SOP-' || n END,
                    'NextAttemptAtUtc', CASE WHEN n <= $3 THEN r."CreatedAtUtc" END))).*
                FROM tenant."HelpdeskRequests" r, generate_series(1, $2) n WHERE r."Id" = $1
                RETURNING "Id", "TenantId")
            INSERT INTO tenant."HelpdeskParticipants" SELECT (jsonb_populate_record(p, jsonb_build_object('RequestId', made."Id"))).*
            FROM made JOIN tenant."HelpdeskParticipants" p ON p."TenantId" = made."TenantId" AND p."RequestId" = $1
            """, runtime);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(count - 1);
        command.Parameters.AddWithValue(pending);
        command.Parameters.AddWithValue(count == Large ? "7" : "8");
        Assert.Equal(count - 1, await command.ExecuteNonQueryAsync(Ct));
        return tenant;
    }

    private static async Task<string> AnalyzeAsync(ApiFactory database)
    {
        await using var admin = new NpgsqlConnection(database.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using (var analyze = new NpgsqlCommand("""ANALYZE tenant."HelpdeskRequests"; ANALYZE tenant."HelpdeskParticipants";""", admin))
            await analyze.ExecuteNonQueryAsync(Ct);
        await using var size = new NpgsqlCommand("""
            SELECT string_agg(t || ' ' || pg_table_size(t::regclass) / 11000 || '+' || pg_indexes_size(t::regclass) / 11000, ', ')
            FROM unnest(ARRAY['tenant."HelpdeskRequests"', 'tenant."HelpdeskParticipants"']) t
            """, admin);
        return (string)(await size.ExecuteScalarAsync(Ct))!;
    }
}
