using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    private const string RecordSearchTool = "org_form_record_search_v1";

    [Fact]
    public async Task Mcp_search_matches_the_sheet_filters_order_and_tenant_boundary()
    {
        var data = await SeedLogicAsync("Planilla por MCP", withCompany: true);
        using var owner = data.World.Client;
        using var mcp = FormsTestData.Client(factory);
        var secret = await IssueSearchIntegrationAsync(data.World);

        var state = new { filters = new { state = new[] { "Received" } } };
        var old = await SearchMcpResultAsync(mcp, secret, data.World.FormId, state);
        Assert.True(old.GetProperty("isError").GetBoolean());
        var current = McpSearchPage(await SearchMcpResultAsync(mcp, secret, data.World.FormId, state,
            "org_form_record_search_v2"));
        Assert.NotEmpty(current.GetProperty("items").EnumerateArray());
        Assert.All(current.GetProperty("items").EnumerateArray(), item => Assert.True(item.TryGetProperty("state", out _)));

        var quantity = new { fieldId = data.Quantity, @operator = "gte", values = new[] { "10" } };
        var text = new { fieldId = data.ItemText, @operator = "contains", values = new[] { "motor" } };
        await AssertMcpSearchMatchesSheetAsync(mcp, secret, data.World, new
        {
            filters = new { companies = new[] { "none", data.Company!.Value.ToString("D") }, conditions = new[] { quantity, text } },
        }, [data.SameItem]);
        await AssertMcpSearchMatchesSheetAsync(mcp, secret, data.World, new
        {
            filters = new
            {
                versions = new[] { 2 },
                respondents = new[] { new { kind = "Member", id = data.World.OwnerId } },
                received = new { fromUtc = StartUtc.AddHours(2), toUtc = StartUtc.AddHours(4) },
                conditions = new[] { quantity },
            },
            sort = "field",
            sortFieldId = data.Total,
        }, [data.SameItem, data.SplitItems]);
        await AssertMcpSearchMatchesSheetAsync(mcp, secret, data.World, new
        {
            filters = new { companies = new[] { data.Company!.Value }, conditions = new[] { quantity } },
        }, [data.SameItem]);

        var legacy = await SearchMcpResultAsync(mcp, secret, data.World.FormId, new
        {
            search = "MOTOR",
            submittedFromUtc = StartUtc.AddHours(2),
            submittedToUtc = StartUtc.AddHours(3),
        });
        Assert.Equal([data.SplitItems], RecordIds(McpSearchPage(legacy)));

        var foreign = await FormsTestData.BusinessAsync(factory, "Empresa de otra organización");
        using var foreignClient = foreign.Client;
        var foreignCompany = await OrganizationJourney.CreateCompanyAsync(foreignClient, "Empresa ajena", Ct);
        await AssertMcpSearchMatchesSheetAsync(mcp, secret, data.World, new
        {
            filters = new { companies = new[] { foreignCompany } },
        }, []);

        foreach (var filters in new object[]
        {
            new { tenantId = foreign.TenantId },
            new { conditions = new[] { new { fieldId = data.ItemText, @operator = "unknown" } } },
            new { versions = Enumerable.Repeat(2, FormRecordCondition.MaxValues + 1).ToArray() },
        })
        {
            var invalid = await SearchMcpResultAsync(mcp, secret, data.World.FormId, new { filters });
            Assert.True(invalid.GetProperty("isError").GetBoolean());
            var payload = invalid.GetProperty("structuredContent");
            Assert.Equal(CapabilityErrors.NotAvailableCode, payload.GetProperty("code").GetString());
            Assert.False(payload.TryGetProperty("value", out _));
        }
    }

    [Fact]
    public async Task Mcp_search_today_uses_the_civil_date_of_the_organization()
    {
        var data = await SeedLogicAsync("Fecha civil por MCP");
        using var owner = data.World.Client;
        var secret = await IssueSearchIntegrationAsync(data.World);
        var member = await AddAccountAsync("Persona de la fecha civil");
        await OrganizationJourney.AddActiveMemberAsync(factory, data.World.TenantId, member, Ct);
        var utcMidnight = TimeProvider.System.GetUtcNow().UtcDateTime.Date.AddDays(1);
        var clock = new FakeTimeProvider(new DateTimeOffset(utcMidnight.AddHours(1)));
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var mcp = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var localStartUtc = utcMidnight.AddDays(-1).AddHours(3);
        var included = await AddCivilRangeRecordsAsync(data.World, member, localStartUtc);
        var searched = await SearchMcpResultAsync(mcp, secret, data.World.FormId, new
        {
            filters = new { received = new { preset = "Today" }, respondents = new[] { new { kind = "Member", id = member } } },
        });
        Assert.Equal([included], RecordIds(McpSearchPage(searched)));
    }

    private async Task<Guid> AddCivilRangeRecordsAsync(World world, Guid member, DateTime localStartUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        FormRecord At(int number, DateTime instantUtc) => FormRecord.CreateMember(world.FormId, world.VersionIds[2], number,
            Guid.NewGuid().ToString("D"), "whatsapp", member, [], instantUtc, instantUtc);
        var included = At(11, localStartUtc);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(At(10, localStartUtc.AddMinutes(-1)), included, At(12, localStartUtc.AddDays(1)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return included.Id;
    }

    [Fact]
    public async Task Mcp_keeps_each_form_contract_and_never_inherits_an_approvers_personal_queue()
    {
        var data = await SeedLogicAsync("Dos versiones por MCP", withCompany: true);
        using var owner = data.World.Client;
        using var mcp = FormsTestData.Client(factory);
        var secret = await IssueSearchIntegrationAsync(data.World, withApproval: true);
        var listing = await CallFormMcpAsync(mcp, secret, "tools/list");
        var tools = listing.GetProperty("result").GetProperty("tools").EnumerateArray()
            .ToDictionary(row => row.GetProperty("name").GetString()!, StringComparer.Ordinal);
        foreach (var version in new[] { 1, 2 })
        {
            var search = tools[$"org_form_record_search_v{version}"].GetProperty("inputSchema");
            var filters = search.GetProperty("properties").GetProperty("filters").GetProperty("properties");
            Assert.Equal(version == 2, filters.TryGetProperty("state", out _));
            Assert.Contains($"form_submissions_v{version}", tools.Keys);
            var name = $"org_form_record_v{version}";
            Assert.Contains(name, tools.Keys);
            var arguments = new { formId = data.World.FormId, recordId = data.SameItem };
            var reply = await CallFormMcpAsync(mcp, secret, "tools/call", new { name, arguments });
            var record = McpSearchPage(reply.GetProperty("result"));
            Assert.Equal(data.SameItem, record.GetProperty("id").GetGuid());
            Assert.Equal(version == 2, record.TryGetProperty("state", out _));
        }
        foreach (var name in new[] { "my_notices_v1", "my_approvals_v1", "my_submissions_v1" })
        {
            Assert.DoesNotContain(name, tools.Keys);
            var denied = await CallFormMcpAsync(mcp, secret, "tools/call", new { name, arguments = new { } });
            Assert.Equal(-32602, denied.GetProperty("error").GetProperty("code").GetInt32());
        }
    }

    private async Task<string> IssueSearchIntegrationAsync(World world, bool withApproval = false)
    {
        await EnableRecordMcpAsync(world.TenantId);
        using var role = await AccountJourney.PostAsync(world.Client, "/api/roles", new
        {
            name = "Buscar respuestas",
            scope = "Organization",
            permissions = withApproval
                ? new[] { Permissions.Forms.RecordsRead, Permissions.Forms.ApprovalsDecide }
                : new[] { Permissions.Forms.RecordsRead },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = await role.Content.ReadFromJsonAsync<Guid>(Ct);
        using var created = await AccountJourney.PostAsync(world.Client, "/api/organization/integrations",
            new { name = "Búsqueda por MCP", expiresInDays = 90, roles = new[] { new { roleId } } }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;
    }

    private static async Task AssertMcpSearchMatchesSheetAsync(HttpClient mcp, string secret, World world, object request, Guid[] expected)
    {
        var (status, sheet) = await SearchAsync(world, request);
        Assert.Equal(HttpStatusCode.OK, status);
        var mcpPage = McpSearchPage(await SearchMcpResultAsync(mcp, secret, world.FormId, request));
        Assert.Equal(expected, RecordIds(sheet));
        Assert.Equal(RecordIds(sheet), RecordIds(mcpPage));
        Assert.Equal(sheet.GetProperty("totalCount").GetInt32(), mcpPage.GetProperty("totalCount").GetInt32());
    }

    private static async Task<JsonElement> SearchMcpResultAsync(HttpClient mcp, string secret, Guid formId, object filters, string tool = RecordSearchTool)
    {
        var arguments = JsonSerializer.SerializeToElement(filters).EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        arguments["formId"] = JsonSerializer.SerializeToElement(formId);
        arguments["page"] = JsonSerializer.SerializeToElement(1);
        arguments["pageSize"] = JsonSerializer.SerializeToElement(10);
        var reply = await CallFormMcpAsync(mcp, secret, "tools/call", new { name = tool, arguments });
        return reply.GetProperty("result");
    }

    private static JsonElement McpSearchPage(JsonElement result)
    {
        var payload = result.GetProperty("structuredContent");
        Assert.False(result.TryGetProperty("isError", out var error) && error.GetBoolean(), payload.GetRawText());
        return payload.GetProperty("value");
    }

    private static Guid[] RecordIds(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];
}
