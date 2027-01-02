using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>El canal de la auditoría: cómo se lee, su filtro y que una organización no ve lo que se hizo por otra.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationAuditChannelTests(ApiFactory factory)
{
    private const string Path = "/api/organization/audit?period=all&limit=50";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("es-AR", "por WhatsApp", "por MCP")]
    [InlineData("en-US", "via WhatsApp", "via MCP")]
    public async Task The_channel_is_shown_translated_filtered_and_isolated(string culture, string byWhatsApp, string byMcp)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "Canal de auditoría", Ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Canal de auditoría ajena", Ct);
        var phone = await SeedAsync(tenant, AuditActorKind.User, owner.UserId, AuditChannel.WhatsApp);
        var integration = await SeedAsync(tenant, AuditActorKind.Integration, Guid.NewGuid(), AuditChannel.Mcp);
        var screen = await SeedAsync(tenant, AuditActorKind.User, owner.UserId, null);
        var foreign = await SeedAsync(other, AuditActorKind.User, owner.UserId, AuditChannel.WhatsApp);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
        client.DefaultRequestHeaders.AcceptLanguage.Clear();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(culture);

        var all = await RowsAsync(client, Path);
        Assert.Equal((byWhatsApp, byMcp), (Text(all[phone]), Text(all[integration])));
        // Lo hecho en la pantalla y lo anterior a este dato no dicen por dónde.
        Assert.Null(Text(all[screen]));
        Assert.DoesNotContain(foreign, all.Keys);

        Assert.Equal([phone], (await RowsAsync(client, Path + "&channel=WhatsApp")).Keys);
        Assert.Equal([integration], (await RowsAsync(client, Path + "&channel=Mcp")).Keys);
        Assert.Empty((await RowsAsync(client, Path + "&channel=WhatsApp&actorKind=Integration")).Keys);
        var actors = await client.GetFromJsonAsync<JsonElement>("/api/organization/audit/actors/paged?period=all&channel=Mcp", Ct);
        Assert.Equal("Integration", Assert.Single(actors.GetProperty("items").EnumerateArray()).GetProperty("actorKind").GetString());
        foreach (var route in new[] { Path + "&channel=Telegram", "/api/organization/audit/actors/paged?period=all&channel=1" })
        {
            using var invalid = await client.GetAsync(route, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    private static string? Text(JsonElement row) => row.TryGetProperty("channelText", out var text) ? text.GetString() : null;

    private static async Task<Dictionary<Guid, JsonElement>> RowsAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid());
    }

    private async Task<Guid> SeedAsync(Guid tenantId, AuditActorKind kind, Guid actorId, AuditChannel? channel)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var entry = AuditEntry.Create(tenantId, kind, actorId, AuditAction.Updated, nameof(Member), Guid.NewGuid(), "{}",
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, channel);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(entry);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return entry.Id;
    }
}
