using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ClosedXML.Excel;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Entry_channel_filters_the_sheet_and_navigation_but_counts_both_facet_options()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Canal de respuestas");
        using var owner = client;
        var (form, version, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "CHN", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var fieldId = questions[0].GetProperty("fieldId").GetGuid();
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        var whatsapp = (await CaptureInScopeAsync(tenantId, new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():N}",
            form, version, StructuredRecipient.Member(ownerId), now, [new StructuredCapturedValue(fieldId, Text: "WhatsApp")]))).Value;
        using var submitted = await SendEntryAsync(owner, form, version, Guid.NewGuid(), new[] { new { fieldId, value = "App" } });
        submitted.EnsureSuccessStatusCode();
        var receipt = await submitted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var web = receipt.GetProperty("recordId").GetGuid();
        var path = $"{FormsTestData.Forms}/{form:D}/records";
        var filters = new { channel = new[] { "web" } };

        using var search = await owner.PostAsJsonAsync(path + "/search", new { filters }, Ct);
        search.EnsureSuccessStatusCode();
        var page = await search.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(web, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var facets = await owner.PostAsJsonAsync(path + "/facets", new { filters, dimensions = new[] { "channel" } }, Ct);
        facets.EnsureSuccessStatusCode();
        var result = await facets.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(1, result.GetProperty("total").GetInt32());
        var options = Assert.Single(result.GetProperty("dimensions").EnumerateArray()).GetProperty("options").EnumerateArray();
        Assert.Equal(["web:1", "whatsapp:1"], options.Select(row => $"{row.GetProperty("value").GetString()}:{row.GetProperty("count").GetInt32()}").Order());
        using var excluded = await owner.PostAsJsonAsync(path + $"/{whatsapp.RecordId:D}/navigation", new { filters }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, excluded.StatusCode);
        var detail = await owner.GetFromJsonAsync<JsonElement>(path + $"/{web:D}", Ct);
        Assert.Equal(detail.GetProperty("submittedAtUtc").GetDateTime(), detail.GetProperty("enteredBy").GetProperty("atUtc").GetDateTime());

        using var dashboard = await owner.PostAsJsonAsync(path + "/dashboard", new { filters }, Ct);
        dashboard.EnsureSuccessStatusCode();
        Assert.Equal(1, (await dashboard.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("total").GetInt32());
        using var exported = await owner.PostAsJsonAsync(path + "/export", new { filters }, Ct);
        exported.EnsureSuccessStatusCode();
        using var workbook = new XLWorkbook(await exported.Content.ReadAsStreamAsync(Ct));
        var sheet = Assert.Single(workbook.Worksheets);
        var channel = Assert.Single(sheet.FirstRowUsed()!.CellsUsed(), cell => cell.GetString() == "Canal").Address.ColumnNumber;
        Assert.Equal("App", Assert.Single(sheet.RowsUsed().Skip(1)).Cell(channel).GetString());
    }

    [Fact]
    public async Task The_submissions_report_groups_and_filters_by_channel()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Canal del reporte");
        using var owner = client;
        var (form, version, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Reporte",
            "RCH", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = false }]);
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        await CaptureInScopeAsync(tenantId, new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():N}", form, version,
            StructuredRecipient.Member(ownerId), now, []));
        using var submitted = await SendEntryAsync(owner, form, version, Guid.NewGuid(), Array.Empty<object>());
        submitted.EnsureSuccessStatusCode();

        var query = ReportDatasetJourney.Query("form_submissions", [new("form", ReportFilterOperator.Eq, Value: $"{form:D}")], ["channel"]);
        var grouped = await ReportDatasetJourney.RunAsync(factory, tenantId, query);
        Assert.Contains(grouped.Rows, row => row.SequenceEqual(new object?[] { "whatsapp", 1m }));
        Assert.Contains(grouped.Rows, row => row.SequenceEqual(new object?[] { "web", 1m }));
        var filtered = ReportDatasetJourney.Query("form_submissions",
            [new("channel", ReportFilterOperator.Eq, Value: "web")], ["channel"]);
        var named = await ReportDatasetJourney.RunAsync(factory, tenantId, filtered, named: true);
        Assert.Equal(new object?[] { "App", 1m }, Assert.Single(named.Rows));
    }
}
