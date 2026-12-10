using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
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
        var values = detail.GetProperty("value").GetProperty("values");
        Assert.Equal(3, values.GetProperty(data.Block.ToString()).GetProperty("rows").GetArrayLength());
        Assert.Equal("ARS", values.GetProperty(data.Total.ToString()).GetProperty("currency").GetString());
        Assert.False(detail.TryGetProperty("assistantProjection", out _));

        await ReadCapabilityAsync(otherTenant, "org_form_record_search", request, expectedError: "Forms.Definition.NotFound");
    }

    private async Task<JsonElement> ReadCapabilityAsync(Guid tenantId, string key, object arguments, string? expectedError = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = services.GetServices<IReadCapabilitySource>().Single(item => item.Capabilities.Any(call => call.Key == key));
        var definition = source.Capabilities.Single(call => call.Key == key);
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
