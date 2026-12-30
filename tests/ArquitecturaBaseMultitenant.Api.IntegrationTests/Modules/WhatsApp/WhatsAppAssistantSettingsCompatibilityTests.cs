using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Un cliente anterior no deshace la decisión de la organización cuando edita otra opción.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAssistantSettingsCompatibilityTests(ApiFactory factory)
{
    [Fact]
    public async Task Employee_channel_starts_disabled_and_an_older_put_preserves_the_organization_choice()
    {
        const string path = "/api/organization/assistant/settings";
        var ct = TestContext.Current.CancellationToken;
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Compatibilidad de configuración", ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, organization);
        await AssistantTestData.EnableAsync(factory, organization);
        var initial = await client.GetFromJsonAsync<JsonElement>(path, ct);
        Assert.False(initial.GetProperty("employeeWhatsAppEnabled").GetBoolean());
        var modelId = initial.GetProperty("platformKeyModels")[0].GetProperty("id").GetGuid();
        using var changed = await client.PutAsJsonAsync(path, new
        {
            mode = "PlatformKey",
            modelId,
            effort = "low",
            keyAction = "keep",
            version = initial.GetProperty("version").GetUInt32(),
            employeeWhatsAppEnabled = true,
        }, ct);
        var version = await SavedVersion.ReadAsync(changed, ct);
        using var legacy = await client.PutAsJsonAsync(path, new
        {
            mode = "PlatformKey",
            modelId,
            effort = "low",
            keyAction = "keep",
            version,
        }, ct);
        await SavedVersion.ReadAsync(legacy, ct);
        var saved = await client.GetFromJsonAsync<JsonElement>(path, ct);
        Assert.True(saved.GetProperty("employeeWhatsAppEnabled").GetBoolean());
    }
}
