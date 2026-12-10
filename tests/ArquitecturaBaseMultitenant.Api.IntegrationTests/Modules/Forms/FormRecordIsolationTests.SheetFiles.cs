using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ClosedXML.Excel;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task File_answers_appear_in_the_sheet_detail_and_excel_and_have_no_sort_or_facet()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var first = await StageFileAsync(tenantId, fieldId, 0);
        var second = await StageFileAsync(tenantId, fieldId, 1);
        var saved = await CaptureInScopeAsync(tenantId, capture with
        {
            Files =
            [
                second with { File = second.File with { FileName = "segunda.png" } },
                first with { File = first.File with { FileName = "primera.png" } },
            ],
        });
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);

        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsExport);
        var form = $"{FormsTestData.Forms}/{capture.DefinitionId}";
        var records = $"{form}/records";
        var columns = await reader.GetFromJsonAsync<JsonElement>($"{records}/columns", Ct);
        var column = Assert.Single(columns.GetProperty("columns").EnumerateArray());
        Assert.False(column.GetProperty("sortable").GetBoolean());

        async Task<JsonElement> SearchAsync(string condition)
        {
            using var response = await reader.PostAsJsonAsync($"{records}/search",
                new { filters = new { conditions = new[] { new { fieldId, @operator = condition } } } }, Ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
            return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        }

        var page = await SearchAsync("answered");
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        var value = row.GetProperty("values").GetProperty(fieldId.ToString());
        Assert.Equal("files", value.GetProperty("kind").GetString());
        Assert.Equal(["primera.png", "segunda.png"], value.GetProperty("files").EnumerateArray()
            .Select(file => file.GetProperty("name").GetString()));
        Assert.All(value.GetProperty("files").EnumerateArray(), file =>
        {
            Assert.Equal(fieldId, file.GetProperty("fieldId").GetGuid());
            Assert.Equal("Image", file.GetProperty("kind").GetString());
            Assert.True(file.GetProperty("hasThumbnail").GetBoolean());
        });
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await SearchAsync("unanswered")).GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await SearchAsync("notAsked")).GetProperty("totalCount").GetInt32());

        var detail = await reader.GetFromJsonAsync<JsonElement>($"{records}/{saved.Value.RecordId}", Ct);
        Assert.Equal(value.GetRawText(), detail.GetProperty("values").GetProperty(fieldId.ToString()).GetRawText());

        using var sorting = await reader.PostAsJsonAsync($"{records}/search", new { sort = "field", sortFieldId = fieldId }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sorting.StatusCode);
        using var facets = await reader.PostAsJsonAsync($"{records}/facets", new { dimensions = new[] { $"field:{fieldId:D}" } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, facets.StatusCode);

        using var exported = await reader.PostAsJsonAsync($"{records}/export", new { columns = "All" }, Ct);
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        await using var bytes = await exported.Content.ReadAsStreamAsync(Ct);
        using var workbook = new XLWorkbook(bytes);
        var sheet = workbook.Worksheet(1);
        var fileColumn = Assert.Single(sheet.Row(1).CellsUsed(), cell => cell.GetString() == "Entrada").Address.ColumnNumber;
        Assert.Equal("2: primera.png; segunda.png", sheet.Cell(2, fileColumn).GetString());
    }

    [Fact]
    public async Task Lifecycle_only_discloses_attachments_to_a_reader_of_responses()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var route = $"{FormsTestData.Forms}/{capture.DefinitionId}/lifecycle";
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, Permissions.Forms.RecordsRead);
        var empty = await reader.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.False(empty.GetProperty("hasFiles").GetBoolean());

        var file = await StageFileAsync(tenantId, fieldId, 0);
        var saved = await CaptureInScopeAsync(tenantId, capture with { Files = [file] });
        Assert.True(saved.IsSuccess);

        var visible = await reader.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.True(visible.GetProperty("hasFiles").GetBoolean());
        using var withoutRecords = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        var hidden = await withoutRecords.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.True(!hidden.TryGetProperty("hasFiles", out var hasFiles) || hasFiles.ValueKind == JsonValueKind.Null);
    }
}
