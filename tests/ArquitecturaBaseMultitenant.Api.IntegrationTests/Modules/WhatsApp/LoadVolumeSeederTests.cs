using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La siembra de la prueba de carga manual (E18, KAN-728, <c>scripts/carga/</c>) con poco volumen: lo que escribe por SQL lo
/// lee la API real (bandeja, conversación con el texto descifrado, contactos y auditoría), y el ingreso de un operador por la
/// puerta real entrega un token de empresa que la API acepta.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class LoadVolumeSeederTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seeded_volume_is_read_by_the_real_api_with_a_load_session()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var channelId = await WhatsAppBrowserControl.ConnectOrganizationNumberAsync(host.Services, tenantId, "load-test-" + suffix,
            "load-waba-" + suffix, Ct);

        var counts = await LoadVolumeSeeder.SeedAsync(host.Services, LoadVolumeSeeder.SuperuserConnectionString(factory), tenantId,
            channelId, new LoadVolume(5, 22, 7), Ct);

        Assert.Equal(new LoadVolumeCounts(5, 5, 20, 7), counts);
        await BackdateSignupCodesAsync(owner.Email.Value);
        using var client = WhatsAppAttentionJourney.Client(host);
        var token = await LoadSessionIssuer.SignInAsync(client, host.Services, owner.Email.Value, tenantId,
            "https://localhost:5174/auth/callback", Ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var inbox = await GetAsync(client, "/api/organization/whatsapp/customers/conversations?state=All&page=1&pageSize=50");
        var page = inbox.GetProperty("conversations");
        Assert.Equal(5, page.GetProperty("totalCount").GetInt32());
        Assert.Contains(LoadVolumeSeeder.SampleText, page.GetRawText(), StringComparison.Ordinal);
        var chatId = page.GetProperty("items")[0].GetProperty("id").GetGuid();
        var conversation = await GetAsync(client, $"/api/organization/whatsapp/customers/conversations/{chatId:D}?page=1&pageSize=50");
        Assert.Equal(4, conversation.GetProperty("messages").GetProperty("totalCount").GetInt32());
        Assert.Contains(LoadVolumeSeeder.SampleText, conversation.GetProperty("messages").GetRawText(), StringComparison.Ordinal);
        var contacts = await GetAsync(client, "/api/organization/whatsapp/contacts?page=1&pageSize=50");
        Assert.Equal(5, contacts.GetProperty("contacts").GetProperty("totalCount").GetInt32());
        var audit = await GetAsync(client, "/api/organization/audit?limit=50");
        Assert.True(audit.GetProperty("items").GetArrayLength() >= 7);
    }

    [Fact]
    public void A_volume_out_of_range_is_rejected_before_writing()
    {
        Assert.Throws<ArgumentException>(() => new LoadVolume(LoadVolume.MaxContacts + 1, 0, 0).Validate());
        Assert.Throws<ArgumentException>(() => new LoadVolume(0, 10, 0).Validate());
        Assert.Throws<ArgumentException>(() => new LoadVolume(1, 1, -1).Validate());
    }

    // El código del registro recién consumido no debe frenar el ingreso por la espera entre envíos, como en AccountJourney.
    private async Task BackdateSignupCodesAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var setupAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(-1);
        await services.GetRequiredService<ApplicationDbContext>().LoginCodes.Where(code => code.Destination == email)
            .ExecuteUpdateAsync(setters => setters.SetProperty(code => code.CreatedAtUtc, setupAtUtc), Ct);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }
}
