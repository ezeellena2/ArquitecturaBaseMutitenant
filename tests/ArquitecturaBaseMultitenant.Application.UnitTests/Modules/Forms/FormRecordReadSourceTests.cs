using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRecordReadSourceTests
{
    [Fact]
    public void Search_and_detail_keep_version_one_and_also_publish_state_in_version_two()
    {
        var source = new FormRecordReadSource(null!, null!);
        foreach (var key in new[] { FormRecordReadSource.Get, FormRecordReadSource.Search })
            Assert.Equal([1, 2], source.Capabilities.Where(item => item.Key == key).Select(item => item.Version).Order());
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public async Task Attachments_are_counted_and_omitted_answers_mark_the_projection_as_partial(bool search, int version)
    {
        var fileId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var fileField = Guid.NewGuid();
        var noteField = Guid.NewGuid();
        var numberField = Guid.NewGuid();
        var time = new DateTime(2026, 12, 10, 11, 0, 0, DateTimeKind.Utc);
        var row = new FormRecordDetailResponse(Guid.NewGuid(), "SOL-000001", 1, time, "whatsapp",
            new(FormRespondentKind.Member, userId, "Rosa de prueba"), [], "Solicitud", [], [],
            new Dictionary<Guid, FormRecordValueResponse?>
            {
                [fileField] = new FormRecordFilesValueResponse([new(fileId, fileField, "reserva.pdf", StructuredRecordFileKind.Document,
                    "application/pdf", 123, false)]),
                [noteField] = new FormRecordTextValueResponse("Texto de la respuesta"),
                [numberField] = new FormRecordNumberValueResponse("12.5"),
            }, null, null, null);
        var source = new FormRecordReadSource(null!, new Records(row));
        var call = source.Capabilities.Single(item => item.Version == version && item.Key == (search ? FormRecordReadSource.Search : FormRecordReadSource.Get));
        var arguments = new CapabilityArguments(JsonSerializer.SerializeToElement(new { formId = Guid.NewGuid(), recordId = row.Id, page = 1, pageSize = 10 }));
        var result = await source.ExecuteAsync(call, arguments, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        var mcp = JsonSerializer.SerializeToElement(result.Value, result.Value.GetType(), JsonSerializerOptions.Web);
        var value = mcp.GetProperty("value");
        var files = (search ? value.GetProperty("items")[0] : value).GetProperty("values").GetProperty(fileField.ToString());
        Assert.Equal("files", files.GetProperty("kind").GetString());
        Assert.Equal(1, files.GetProperty("count").GetInt32());
        Assert.True(files.GetProperty("answered").GetBoolean());
        Assert.DoesNotContain("reserva.pdf", mcp.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(fileId.ToString(), mcp.GetRawText(), StringComparison.Ordinal);

        var projection = Assert.IsType<CapabilityAssistantProjection>(result.Value.AssistantProjection);
        Assert.Equal([userId], projection.SubjectUserIds);
        var data = JsonSerializer.SerializeToElement(projection.Data, JsonSerializerOptions.Web);
        Assert.True(data.GetProperty("partial").GetBoolean());
        var model = search ? data.GetProperty("items")[0] : data;
        Assert.Equal("12.5", model.GetProperty("values").GetProperty(numberField.ToString()).GetProperty("number").GetString());
        Assert.False(model.GetProperty("values").TryGetProperty(noteField.ToString(), out _));
        Assert.DoesNotContain("Rosa de prueba", model.GetRawText(), StringComparison.Ordinal);
    }

    private sealed class Records(FormRecordDetailResponse row) : IFormRecordQueryService
    {
        public Task<Result<FormRecordDetailResponse>> GetRecordAsync(Guid formId, Guid recordId, CancellationToken ct, FormRecordReadScope scope) =>
            Task.FromResult(Result.Success(row));

        public Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken ct, FormRecordReadScope scope) => throw new NotSupportedException();
        public Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
            CancellationToken ct, FormRecordReadScope scope) => Task.FromResult(Result.Success(new PagedResult<FormRecordRowResponse>(
                [new(row.Id, row.DisplayNumber, row.VersionNumber, row.SubmittedAtUtc, row.Channel, row.Respondent, row.Companies, row.Values)], 1, 10, 1)));
        public Task<Result<FormRecordFacetsResponse>> GetFacetsAsync(Guid formId, FormRecordFacetsRequest request,
            CancellationToken ct, FormRecordReadScope scope) => throw new NotSupportedException();
        public Task<Result<PagedResult<FormRecordFacetOptionResponse>>> ListFacetOptionsAsync(Guid formId,
            FormRecordFacetOptionsRequest request, CancellationToken ct, FormRecordReadScope scope) => throw new NotSupportedException();
        public Task<Result<FormRecordNavigationResponse>> GetNavigationAsync(Guid formId, Guid recordId,
            SearchFormRecordsRequest request, CancellationToken ct, FormRecordReadScope scope) => throw new NotSupportedException();
    }
}
