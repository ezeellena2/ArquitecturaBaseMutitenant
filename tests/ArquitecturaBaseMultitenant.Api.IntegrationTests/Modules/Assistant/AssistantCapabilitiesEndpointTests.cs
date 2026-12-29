using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>La guía de capacidades se arma sin proveedor, con la sesión, los módulos y los permisos vigentes.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantCapabilitiesEndpointTests(ApiFactory factory)
{
    private const string Personal = "/api/me/assistant/capabilities";
    private const string Business = "/api/organization/assistant/capabilities";
    private const string Platform = "/api/platform/assistant/capabilities";
    private const string Catalog = "/api/platform/assistant/catalog";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Personal)]
    [InlineData(Business)]
    [InlineData(Platform)]
    [InlineData(Catalog)]
    public async Task Anonymous_requests_do_not_discover_capabilities(string url)
    {
        using var client = AssistantTestData.Client(factory);
        await AssertStatusAsync(client, url, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Personal_catalog_excludes_company_and_operator_data_and_explains_the_MCP_restriction()
    {
        using var client = AssistantTestData.Client(factory);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        await AssistantTestData.PersonalAsync(factory, true);
        try
        {
            await AssistantExecutionActorTests.AcceptNoticeAsync(client);
            var mine = await ReadAsync(client, Personal + "?all=false", "consumer");
            var account = Item(mine, "read", "my_account");
            Assert.True(Channel(account, "assistant").GetProperty("on").GetBoolean());
            AssertDisabled(account, "mcp");
            Assert.DoesNotContain(mine, item => Key(item) is "org_users" or "platform_accounts");
            await AssertStatusAsync(client, Personal + "?all=true", HttpStatusCode.Forbidden);
        }
        finally
        {
            await AssistantTestData.PersonalAsync(factory, false);
        }
    }

    [Fact]
    public async Task Organization_view_separates_available_reads_from_disabled_modules_and_unqualified_actions()
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Catálogo del equipo", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenant);
        await AssertStatusAsync(owner, Business, HttpStatusCode.NotFound);
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");

        var mine = await ReadAsync(owner, Business, "business");
        Assert.True(Channel(Item(mine, "read", "org_users"), "assistant").GetProperty("on").GetBoolean());
        Assert.Contains(mine, item => Kind(item) == "explain");
        Assert.DoesNotContain(mine, item => Key(item) is "my_account" or "platform_accounts" or "org_forms");
        Assert.DoesNotContain(mine, item => Key(item) == "users.invite" && Kind(item) == "action");

        var all = await ReadAsync(owner, Business + "?all=true", "business");
        Assert.DoesNotContain(all, item => Key(item) is "my_account" or "platform_accounts");
        var forms = Item(all, "read", "org_forms");
        var invite = Item(all, "action", "users.invite");
        Assert.Equal("chat", invite.GetProperty("confirmIn").GetString());
        Assert.Equal("screen", Item(all, "action", "users.remove").GetProperty("confirmIn").GetString());
        Assert.False(string.IsNullOrWhiteSpace(invite.GetProperty("permission").GetString()));
        Assert.NotEqual(AssertDisabled(forms, "assistant"), AssertDisabled(invite, "assistant"));
        Assert.Equal("Solo una persona puede pedir un módulo para la organización.",
            AssertDisabled(Item(all, "action", "modules.request"), "mcp"));
        owner.DefaultRequestHeaders.AcceptLanguage.Clear();
        owner.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        var english = await ReadAsync(owner, Business + "?all=true", "business");
        Assert.Equal("Only a person can request a module for the organization.",
            AssertDisabled(Item(english, "action", "modules.request"), "mcp"));
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public async Task Notices_and_forms_are_listed_once_per_operation_and_keep_their_channel_permissions(string language)
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Preguntar por avisos", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenant);
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");
        owner.DefaultRequestHeaders.AcceptLanguage.Clear();
        owner.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        var mine = await ReadAsync(owner, Business, "business");
        AssertDisabled(Item(mine, "read", "my_notices"), "mcp");
        Assert.DoesNotContain(mine, item => Key(item) is "my_submissions" or "my_approvals");
        var all = await ReadAsync(owner, Business + "?all=true", "business");
        Assert.Distinct(all.Select(item => (Kind(item), Key(item), item.GetProperty("version").GetInt32())));
        Assert.Distinct(all.Where(item => Kind(item) is "read" or "report").Select(item => (Kind(item), Key(item))));
        foreach (var key in new[] { "my_notices", "my_approvals", "my_submissions" })
            AssertDisabled(Item(all, "read", key), "mcp");
        foreach (var key in new[] { "org_form_record_search", "org_form_record", "form_submissions" })
        {
            var entry = Assert.Single(all, item => Key(item) == key);
            Assert.Equal(2, entry.GetProperty("version").GetInt32());
            Assert.Equal(key == "form_submissions" ? "report" : "read", Kind(entry));
            AssertDisabled(entry, "assistant");
        }
    }

    [Fact]
    public async Task Enabled_forms_publish_the_latest_reads_without_losing_personal_restrictions()
    {
        var (client, tenant, _) = await Forms.FormsTestData.BusinessAsync(factory, "Consultas de la planilla");
        using var owner = client;
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");
        var mine = await ReadAsync(owner, Business, "business");
        foreach (var key in new[] { "org_form_record_search", "org_form_record", "form_submissions" })
        {
            var entry = Assert.Single(mine, item => Key(item) == key);
            Assert.Equal(2, entry.GetProperty("version").GetInt32());
            Assert.True(Channel(entry, "assistant").GetProperty("on").GetBoolean());
        }
        foreach (var key in new[] { "my_notices", "my_submissions", "my_approvals" })
        {
            var entry = Item(mine, "read", key);
            Assert.True(Channel(entry, "assistant").GetProperty("on").GetBoolean());
            AssertDisabled(entry, "mcp");
        }
    }

    [Fact]
    public async Task A_member_needs_use_to_discover_and_configure_to_request_the_whole_organization()
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Acceso al catálogo", Ct);
        await AssistantTestData.EnableAsync(factory, tenant);

        using var blocked = AssistantTestData.Client(factory);
        await JoinAsync(blocked, tenant, [Permissions.Audit.Read]);
        await AssertStatusAsync(blocked, Business, HttpStatusCode.Forbidden);

        using var reader = AssistantTestData.Client(factory);
        await JoinAsync(reader, tenant, [Permissions.Assistant.Use, Permissions.Audit.Read]);
        await AssistantExecutionActorTests.AcceptNoticeAsync(reader, "/api/organization/assistant/notice");
        var mine = await ReadAsync(reader, Business + "?all=false", "business");
        Assert.True(Channel(Item(mine, "read", "org_audit"), "assistant").GetProperty("on").GetBoolean());
        Assert.DoesNotContain(mine, item => Key(item) is "org_users" or "org_roles" or "members" or "users.invite");
        await AssertStatusAsync(reader, Business + "?all=true", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Platform_chat_permission_does_not_grant_the_cross_access_catalog()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId,
            [PlatformPermissions.Assistant.Use, PlatformPermissions.Accounts.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/platform/assistant/notice");
        var mine = await ReadAsync(client, Platform + "?all=false", "platform");
        Assert.True(Channel(Item(mine, "read", "platform_accounts"), "assistant").GetProperty("on").GetBoolean());
        Assert.DoesNotContain(mine, item => Key(item) is "my_account" or "org_users");
        await AssertStatusAsync(client, Catalog, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Platform_reader_sees_all_three_accesses_without_entering_an_organization()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Assistant.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var areas = await AreasAsync(client, Catalog);
        Assert.Equal(["business", "consumer", "platform"],
            areas.Select(AccessOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
        AssertDisabled(Item(Items(areas, "consumer"), "read", "my_account"), "mcp");
        var business = Items(areas, "business");
        var roles = Item(business, "read", "org_roles").GetProperty("description").GetString();
        Assert.DoesNotContain("roleId", roles, StringComparison.Ordinal);
        Assert.DoesNotContain(business, item => item.GetProperty("description").GetString()!.Contains("companyId", StringComparison.Ordinal));
        AssertDisabled(Item(business, "action", "users.invite"), "assistant");
        Assert.Contains(business, item => Kind(item) == "report" && Key(item) == "members");
        AssertDisabled(Item(Items(areas, "platform"), "read", "platform_accounts"), "mcp");
    }

    private async Task JoinAsync(HttpClient client, Guid tenantId, string[] permissions)
    {
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var role = Role.Create("Catálogo " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(role,
                RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
    }

    private static async Task AssertStatusAsync(HttpClient client, string url, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(url, Ct);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<JsonElement[]> ReadAsync(HttpClient client, string url, string access)
    {
        var areas = await AreasAsync(client, url);
        Assert.All(areas, area => Assert.Equal(access, AccessOf(area)));
        return Items(areas, access);
    }

    private static async Task<JsonElement[]> AreasAsync(HttpClient client, string url)
    {
        var response = await client.GetFromJsonAsync<JsonElement>(url, Ct);
        var areas = response.GetProperty("areas").EnumerateArray().ToArray();
        Assert.NotEmpty(areas);
        Assert.All(areas, area =>
        {
            Assert.False(string.IsNullOrWhiteSpace(area.GetProperty("area").GetString()));
            var items = area.GetProperty("items").EnumerateArray().ToArray();
            Assert.NotEmpty(items);
            Assert.All(items, item =>
            {
                Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("description").GetString()));
                Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("example").GetString()));
                Assert.DoesNotContain(item.GetProperty("channels").EnumerateArray(),
                    channel => channel.GetProperty("channel").GetString() == "whatsapp");
            });
        });
        return areas;
    }

    private static JsonElement[] Items(IEnumerable<JsonElement> areas, string access) =>
        [.. areas.Where(area => AccessOf(area) == access).SelectMany(area => area.GetProperty("items").EnumerateArray())];

    private static string AccessOf(JsonElement area) => area.GetProperty("access").GetString()!;
    private static string Key(JsonElement item) => item.GetProperty("key").GetString()!;
    private static string Kind(JsonElement item) => item.GetProperty("kind").GetString()!;

    private static JsonElement Item(JsonElement[] items, string kind, string key) =>
        Assert.Single(items, item => Kind(item) == kind && Key(item) == key && item.GetProperty("version").GetInt32() == 1);

    private static JsonElement Channel(JsonElement item, string name) =>
        Assert.Single(item.GetProperty("channels").EnumerateArray(), channel => channel.GetProperty("channel").GetString() == name);

    private static string AssertDisabled(JsonElement item, string name)
    {
        var channel = Channel(item, name);
        Assert.False(channel.GetProperty("on").GetBoolean());
        var reason = channel.GetProperty("reason").GetString();
        Assert.False(string.IsNullOrWhiteSpace(reason));
        return reason;
    }
}
