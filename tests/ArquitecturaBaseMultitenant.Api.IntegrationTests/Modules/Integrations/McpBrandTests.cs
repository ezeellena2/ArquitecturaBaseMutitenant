using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>La marca por el protocolo MCP, con credenciales de ayuda, consulta y gestión sobre la misma organización.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpBrandTests(ApiFactory factory)
{
    [Fact]
    public async Task A_client_can_preview_then_save_one_color_without_overwriting_other_choices()
    {
        var ct = TestContext.Current.CancellationToken;
        using var owner = McpTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Marca de prueba", ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", ct, organization);
        using var client = McpTestData.Client(factory);
        var reader = await McpTestData.IssueAsync(owner, Permissions.Settings.Read);
        var writer = await McpTestData.IssueAsync(owner, Permissions.Settings.Manage);
        var auditor = await McpTestData.IssueAsync(owner, Permissions.Audit.Read);

        var available = await McpTestData.ToolsAsync(client, reader);
        Assert.Contains("org_brand_v1", available);
        Assert.DoesNotContain("org_brand_preview_v1", available);
        Assert.DoesNotContain("brand_edit_v1", available);
        var edit = new { target = organization, version = 0, menu = "#001122", font = "poppins" };
        Assert.True((await McpTestData.CallAsync(client, reader, "brand_edit_v1", edit)).TryGetProperty("error", out _));
        Assert.True((await McpTestData.CallAsync(client, reader, "org_brand_preview_v1", new { edit.menu })).TryGetProperty("error", out _));
        Assert.True((await McpTestData.CallAsync(client, auditor, "org_brand_v1", new { })).TryGetProperty("error", out _));
        var guide = await McpTestData.ReadAsync(client, auditor, "org_help_v1", new { topicKey = "business.brand", language = "es" });
        Assert.Contains("Página pública", Assert.Single(guide.GetProperty("articles").EnumerateArray()).GetProperty("text").GetString()!, StringComparison.Ordinal);

        var before = await ReadAsync();
        Assert.Equal(organization, before.GetProperty("id").GetGuid());
        Assert.Equal(0u, before.GetProperty("version").GetUInt32());
        var initial = await McpTestData.ReadAsync(client, writer, "brand_edit_v1", edit);
        var version = initial.GetProperty("version").GetUInt32();
        var preview = (await McpTestData.ReadAsync(client, writer, "org_brand_preview_v1", new { primary = "#FFD400" })).GetProperty("value");
        Assert.Equal("#001122", preview.GetProperty("colors").GetProperty("menu").GetString());
        Assert.NotEmpty(preview.GetProperty("adjustments").EnumerateArray());
        Assert.Equal(version, (await ReadAsync()).GetProperty("version").GetUInt32());
        var change = new { target = organization, version, primary = "#FFD400" };
        var saved = await McpTestData.ReadAsync(client, writer, "brand_edit_v1", change);
        Assert.NotEmpty(saved.GetProperty("adjustments").EnumerateArray());
        await McpTestData.RejectedAsync(client, writer, "brand_edit_v1", change, RequestErrors.ConcurrencyConflict.Code);
        var after = await ReadAsync();
        Assert.Equal("#FFD400", after.GetProperty("colors").GetProperty("primary").GetString());
        Assert.Equal("#001122", after.GetProperty("colors").GetProperty("menu").GetString());
        Assert.Equal("poppins", after.GetProperty("font").GetString());
        Assert.False(after.TryGetProperty("savedByUserId", out _));

        async Task<JsonElement> ReadAsync() =>
            (await McpTestData.ReadAsync(client, reader, "org_brand_v1", new { })).GetProperty("value");
    }
}
