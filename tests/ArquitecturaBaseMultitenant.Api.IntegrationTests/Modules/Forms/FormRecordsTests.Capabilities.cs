using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task Record_capabilities_read_the_same_sheet_and_respect_the_scope_of_the_form()
    {
        var data = await SeedLogicAsync("Lecturas del catálogo");
        var (other, otherTenant, _) = await FormsTestData.BusinessAsync(factory, "Organización ajena");
        using var otherClient = other;

        var request = new { formId = data.World.FormId, page = 1, pageSize = 20 };
        var expected = await LogicIdsAsync(data.World, new { });
        var page = await ReadCapabilityAsync(data.World.TenantId, "org_form_record_search", request);
        var payload = page.GetProperty("value");
        Assert.Equal(expected, payload.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));

        var detail = await ReadCapabilityAsync(data.World.TenantId, "org_form_record",
            new { formId = data.World.FormId, recordId = data.SameItem });
        Assert.False(detail.GetProperty("value").TryGetProperty("state", out _));
        var second = await ReadCapabilityAsync(data.World.TenantId, "org_form_record", new { formId = data.World.FormId, recordId = data.SameItem }, version: 2);
        Assert.True(second.GetProperty("value").TryGetProperty("state", out _));
        var filtered = await ReadCapabilityAsync(data.World.TenantId, "org_form_record_search",
            new { request.formId, request.page, request.pageSize, filters = new { state = new[] { "PendingApproval" } } }, version: 2);
        Assert.Empty(filtered.GetProperty("value").GetProperty("items").EnumerateArray());
        var values = detail.GetProperty("value").GetProperty("values");
        Assert.Equal(3, values.GetProperty(data.Block.ToString()).GetProperty("rows").GetArrayLength());
        Assert.Equal("ARS", values.GetProperty(data.Total.ToString()).GetProperty("currency").GetString());
        Assert.False(detail.TryGetProperty("assistantProjection", out _));

        await ReadCapabilityAsync(otherTenant, "org_form_record_search", request, expectedError: "Forms.Definition.NotFound");
    }

    [Fact]
    public async Task FormOwnSubmissionReadTests_limits_the_list_to_the_account_and_current_organization()
    {
        var world = await SeedAsync("Respuestas propias");
        using var client = world.Client;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(world.TenantId, TenantKind.Business);
        var reader = services.GetRequiredService<IFormOwnSubmissionReader>();
        var request = new FormOwnSubmissionRequest();
        var own = await reader.ListAsync(world.OwnerId, request, Ct);
        Assert.Equal(4, own.TotalCount);
        Assert.Equal(["VIS-000004", "VIS-000003", "VIS-000002", "VIS-000001"], own.Items.Select(item => item.DisplayNumber));
        Assert.All(own.Items, item => Assert.Equal("Visita técnica", item.Form));
        Assert.Empty((await reader.ListAsync(Guid.NewGuid(), request, Ct)).Items);
        Assert.Empty((await reader.ListAsync(world.OwnerId, request with
        {
            State = Domain.Forms.FormRecordState.PendingApproval,
        }, Ct)).Items);
    }

    private async Task<JsonElement> ReadCapabilityAsync(Guid tenantId, string key, object arguments, string? expectedError = null, int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = services.GetServices<IReadCapabilitySource>().Single(item => item.Capabilities.Any(call => call.Key == key));
        var definition = source.Capabilities.Single(call => call.Key == key && call.Version == version);
        Assert.Equal([Permissions.Forms.RecordsRead], definition.Permissions);
        Assert.Equal("forms", definition.Module);
        var parsed = new CapabilityArguments(JsonSerializer.SerializeToElement(arguments, JsonSerializerOptions.Web));
        var result = await source.ExecuteAsync(definition, parsed, Ct);
        if (expectedError is not null)
        {
            Assert.True(result.IsFailure);
            Assert.Equal(expectedError, result.Error.Code);
            return default;
        }
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.NotNull(result.Value.AssistantProjection);
        return JsonSerializer.SerializeToElement(result.Value, result.Value.GetType(), JsonSerializerOptions.Web);
    }
}
