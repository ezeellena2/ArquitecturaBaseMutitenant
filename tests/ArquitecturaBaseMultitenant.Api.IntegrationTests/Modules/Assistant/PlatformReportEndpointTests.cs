using System.Net;
using System.Net.Http.Json;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Stage = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions.PlatformActionStage;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// El reporte de un operador (P1): <c>organizations@1</c> cuenta organizaciones sin nombrarlas, agrupa las fechas en la zona de su
/// perfil, vuelve a correr con sus permisos de ahora y se descarga. El de otro operador no existe.
/// </summary>
public sealed class PlatformReportEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_operator_counts_organizations_by_month_in_their_zone_and_downloads_the_sheet()
    {
        await using var stage = await Stage.CreateAsync();
        // 01:30 del 1 de diciembre en UTC es todavía noviembre en Buenos Aires, la zona del operador.
        await stage.OrganizationAsync("Reservada Uno S.A.", TenantStatus.PendingApproval, new DateTime(2026, 12, 1, 1, 30, 0, DateTimeKind.Utc));
        await stage.OrganizationAsync("Reservada Dos S.A.", TenantStatus.Active, new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        var query = new
        {
            filters = new[] { new { dimension = "created_at", op = "between", from = "2026-11-01", to = "2026-12-31" } },
            groupBy = new[] { new { dimension = "created_at", bucket = "month" } },
            metrics = new[] { new { key = "count" } },
            sort = new[] { new { key = "created_at" } },
        };
        var (message, tool) = await stage.AskAsync(stage.Client, "report", new() { ["dataset"] = "organizations@1", ["query"] = query });
        Assert.Equal("accepted", tool.GetProperty("outcome").GetString());
        // Al modelo y a la tarjeta, solo cantidades.
        Assert.DoesNotContain("Reservada", tool.ToString(), StringComparison.Ordinal);
        var id = message.GetProperty("report").GetProperty("id").GetGuid();
        Assert.Equal("Organizaciones por alta", message.GetProperty("report").GetProperty("title").GetString());
        var path = $"{Stage.Root}/reports/{id:D}";

        var card = await Stage.ReadAsync(stage.Client, path);
        Assert.Equal(["Alta", "Cantidad"], card.GetProperty("columns").EnumerateArray().Select(column => column.GetProperty("label").GetString()!));
        Assert.Equal([("2026-11-01", 1), ("2026-12-01", 1)],
            card.GetProperty("rows").EnumerateArray().Select(row => (row[0].GetString()![..10], row[1].GetInt32())));
        // Los espacios personales de quienes las registraron no cuentan.
        Assert.True(await stage.QueryAsync(db => db.Tenants.AnyAsync(row => row.Kind == TenantKind.Personal, Ct)));

        using (var csv = await stage.Client.PostAsJsonAsync(path + "/export", new { format = "csv" }, Ct))
        {
            Assert.True(csv.StatusCode == HttpStatusCode.OK, await csv.Content.ReadAsStringAsync(Ct));
            var text = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync(Ct));
            Assert.Contains("Alta;Cantidad", text, StringComparison.Ordinal);
            Assert.Equal(3, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        }
        using (var xlsx = await stage.Client.PostAsJsonAsync(path + "/export", new { format = "xlsx" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
            using var workbook = new XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync(Ct)));
            Assert.Equal(new DateTime(2026, 11, 1), workbook.Worksheet(1).Cell(2, 1).GetDateTime().Date);
        }

        // De otro operador no existe, ni la tarjeta ni la descarga.
        var (_, otherClient) = await stage.OperatorAsync();
        using var other = otherClient;
        using (var foreign = await other.GetAsync(path, Ct))
            Assert.Equal((HttpStatusCode.NotFound, AssistantErrors.ReportNotFoundCode), (foreign.StatusCode, await Stage.CodeAsync(foreign)));
        using (var foreign = await other.PostAsJsonAsync(path + "/export", new { format = "csv" }, Ct))
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        // Sin el permiso individual: ni la tarjeta, ni la planilla, ni uno nuevo.
        await stage.GrantAsync(stage.Session.Account.UserId, [PlatformPermissions.Assistant.Use, PlatformPermissions.Accounts.Manage]);
        var locked = await Stage.ReadAsync(stage.Client, path);
        Assert.Equal("permission", locked.GetProperty("unavailable").GetString());
        Assert.Empty(locked.GetProperty("rows").EnumerateArray());
        using (var denied = await stage.Client.PostAsJsonAsync(path + "/export", new { format = "csv" }, Ct))
            Assert.Equal((HttpStatusCode.Conflict, AssistantErrors.ReportUnavailableCode), (denied.StatusCode, await Stage.CodeAsync(denied)));
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, await stage.RefusedAsync(stage.Client, "report"));
    }

    [Fact]
    public async Task The_platform_dataset_is_only_for_operators_in_the_web_assistant()
    {
        await using var stage = await Stage.CreateAsync();
        using var scope = stage.Session.Host.Services.CreateScope();
        var definition = Assert.Single(scope.ServiceProvider.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets),
            dataset => dataset.Id == "organizations@1");
        Assert.Equal((Access.Platform, null), (definition.Access, definition.SubjectDimension));
        Assert.Equal([PlatformPermissions.Tenants.Read], definition.Permissions);
        Assert.True(definition.Exposure.Allows(CapabilityChannel.Assistant, Access.Platform));
        Assert.False(definition.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Platform));
        Assert.False(definition.Exposure.Allows(CapabilityChannel.Mcp, Access.Platform));
    }
}
