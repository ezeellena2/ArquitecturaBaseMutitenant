using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>La marca pertenece a la organización activa y solo se modifica con la versión que se leyó.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationBrandEndpointTests(ApiFactory factory)
{
    private const string Route = "/api/organization/brand";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_previews_adjustments_saves_once_and_restores_the_default_without_resetting_the_version()
    {
        using var client = Client();
        var id = await SignInAsync(client);
        var initial = await ReadAsync(client);
        Assert.Equal(id, initial.GetProperty("id").GetGuid());
        Assert.Equal(0u, initial.GetProperty("version").GetUInt32());
        Assert.Empty(initial.GetProperty("revisions").EnumerateArray());
        await ExpectNoBrandAsync(client);
        Assert.Equal(0u, (await SaveAsync(client, null, 0)).GetProperty("version").GetUInt32());
        var first = await SaveAsync(client, "#ffd400", 0, "poppins");
        Assert.NotEmpty(first.GetProperty("adjustments").EnumerateArray());
        var version = first.GetProperty("version").GetUInt32();
        Assert.NotEqual(0u, version);
        var same = await SaveAsync(client, "#FFD400", version, "poppins");
        Assert.Equal(version, same.GetProperty("version").GetUInt32());
        var current = await ReadAsync(client);
        Assert.Single(current.GetProperty("revisions").EnumerateArray());
        Assert.DoesNotContain("@", current.GetProperty("savedBy").GetString());
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        var summary = profile.GetProperty("organizationBrand");
        Assert.Equal("#FFD400", summary.GetProperty("colors").GetProperty("primary").GetString());
        Assert.Equal("poppins", summary.GetProperty("font").GetString());
        Assert.False(summary.TryGetProperty("revisions", out _));
        using var identicalStale = await client.PutAsJsonAsync(Route, Body("#FFD400", 0, "poppins"), Ct);
        Assert.Equal(HttpStatusCode.Conflict, identicalStale.StatusCode);
        using var stale = await client.PutAsJsonAsync(Route, Body(null, 0), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var restored = await SaveAsync(client, null, version);
        Assert.NotEqual(version, restored.GetProperty("version").GetUInt32());
        await ExpectNoBrandAsync(client);
        Assert.Equal(2, (await ReadAsync(client)).GetProperty("revisions").GetArrayLength());
    }

    [Fact]
    public async Task Two_first_writers_cannot_replace_one_another()
    {
        using var client = Client();
        await SignInAsync(client);
        var writes = await Task.WhenAll(client.PutAsJsonAsync(Route, Body("#112233", 0), Ct),
            client.PutAsJsonAsync(Route, Body("#443322", 0), Ct));
        using var left = writes[0];
        using var right = writes[1];
        Assert.Single(writes, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(writes, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Single((await ReadAsync(client)).GetProperty("revisions").EnumerateArray());
    }

    [Fact]
    public async Task Invalid_fields_are_localized_at_their_paths_and_never_persisted()
    {
        using var client = Client();
        await SignInAsync(client);
        using var invalid = await client.PutAsJsonAsync(Route,
            new
            {
                colors = new { primary = "#GG1234", menu = " ", menuAccent = "#ABCDEF ", topBar = "red", header = "123456", alternateRow = "" },
                font = "unknown",
            }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Branding.Brand.ColorInvalid", problem.GetProperty("code").GetString());
        foreach (var key in new[]
        {
            "colors.primary", "colors.menu", "colors.menuAccent", "colors.topBar", "colors.header", "colors.alternateRow", "font", "version",
        })
            Assert.True(problem.GetProperty("errors").TryGetProperty(key, out _), key);
        Assert.Equal(0u, (await ReadAsync(client)).GetProperty("version").GetUInt32());
    }

    [Fact]
    public async Task Active_member_sees_only_summary_and_switching_to_personal_removes_it()
    {
        using var client = Client();
        var id = await SignInAsync(client);
        await SaveAsync(client, "#123456", 0);
        using var member = Client();
        var account = await AccountJourney.RegisterAsync(factory, member, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, id, account.UserId, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, id);
        var profile = await member.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        Assert.Equal("#123456", profile.GetProperty("organizationBrand").GetProperty("colors").GetProperty("primary").GetString());
        using var get = await member.GetAsync(Route, Ct);
        using var put = await member.PutAsJsonAsync(Route, Body(null, 0), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        await AccountJourney.AuthorizeAsync(member, "consumer", Ct);
        await ExpectNoBrandAsync(member);
    }

    [Fact]
    public async Task Audit_shows_one_update_with_previous_and_new_color_and_no_revision_entries()
    {
        using var client = Client();
        await SignInAsync(client);
        var saved = await SaveAsync(client, "#00695E", 0);
        await SaveAsync(client, "#1D5FBF", saved.GetProperty("version").GetUInt32());
        var audit = await client.GetFromJsonAsync<JsonElement>("/api/organization/audit?period=all&limit=50", Ct);
        var rows = audit.GetProperty("items").EnumerateArray().ToArray();
        Assert.DoesNotContain(rows, row => row.GetProperty("entityType").GetString() == "OrganizationBrandRevision");
        var row = Assert.Single(rows, x => x.GetProperty("actionText").GetString() == "Cambió la marca de la organización");
        var color = Assert.Single(row.GetProperty("changes").EnumerateArray());
        Assert.Equal("Color principal", color.GetProperty("field").GetString());
        Assert.Equal("#00695E", color.GetProperty("oldValue").GetString());
        Assert.Equal("#1D5FBF", color.GetProperty("newValue").GetString());
    }

    private HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<Guid> SignInAsync(HttpClient client)
    {
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await OrganizationJourney.StageAsync(factory, owner, "Marca de prueba", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, id);
        return id;
    }

    private static async Task ExpectNoBrandAsync(HttpClient client)
    {
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        Assert.True(!me.TryGetProperty("organizationBrand", out var brand) || brand.ValueKind == JsonValueKind.Null);
    }

    private static Task<JsonElement> ReadAsync(HttpClient client) => client.GetFromJsonAsync<JsonElement>(Route, Ct);

    private static object Body(string? primary, uint version, string font = "inter") =>
        new { colors = new { primary }, font, version };

    private static async Task<JsonElement> SaveAsync(HttpClient client, string? primary, uint version, string font = "inter")
    {
        using var response = await client.PutAsJsonAsync(Route, Body(primary, version, font), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
