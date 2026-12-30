using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>La primera conexión general reemplaza la de arranque sin copiar su clave a la auditoría.</summary>
public sealed partial class PlatformJiraConnectionTests
{
    [Theory]
    [InlineData("ficticia-arranque-soporte")]
    [InlineData(" ")]
    public async Task First_save_protects_the_helpdesk_startup_key_and_preserves_legitimate_reasons(string startupKey)
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        var configured = !string.IsNullOrWhiteSpace(startupKey);
        await using var original = jira.Start(database, install: true);
        await using var host = original.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Helpdesk:Jira:BaseUrl", configured ? Site : string.Empty);
            builder.UseSetting("Helpdesk:Jira:AccountEmail", configured ? Email : string.Empty);
            builder.UseSetting("Helpdesk:Jira:ApiToken", startupKey);
        });
        using var manager = Client(host);
        var actor = await OperatorAsync(host, manager);
        var testId = SuccessfulTest(await TestAsync(manager, Initial));
        if (configured)
        {
            var unsafeBody = new { version = 0, testId, reason = $"Reemplazo de {startupKey} por vencimiento" };
            using var rejected = await manager.PutAsJsonAsync(Path, unsafeBody, Ct);
            var events = await SettingsEventsAsync(host.Services, actor);
            Assert.DoesNotContain(startupKey, JsonSerializer.Serialize(events), StringComparison.Ordinal);
            Assert.Empty(events);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            await AssertUnconfiguredAsync(manager);
        }

        const string reason = "Alta de la conexión general";
        using var saved = await manager.PutAsJsonAsync(Path, new { version = 0, testId, reason }, Ct);
        Assert.True((await ReadAsync(saved)).GetProperty("configured").GetBoolean());
        var change = Assert.Single(await SettingsEventsAsync(host.Services, actor));
        Assert.Equal(reason, change.Reason);
        Assert.Equal(First, Assert.Single(jira.Calls));
    }
}
