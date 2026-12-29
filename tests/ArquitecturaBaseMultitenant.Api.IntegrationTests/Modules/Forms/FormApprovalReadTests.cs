using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Las consultas personales respetan el rol que decide y el autor de la respuesta.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormApprovalReadTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_assigned_approver_sees_the_oldest_wait_and_only_the_owner_sees_submissions()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Consulta de aprobaciones");
        using var owner = client;
        using var approver = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, approver, Ct);
        var member = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        var date = new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
        var (formId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "APR", 2, date);
        await FormsContractExamplesTests.SeedApprovalExamplesAsync(factory, tenantId, ownerId, member, formId, ids, date);

        var summary = await AskAsync(account.UserId, tenantId, "my_approvals");
        Assert.Equal(2, Assert.Single(summary.GetProperty("items").EnumerateArray()).GetProperty("pending").GetInt32());
        Assert.Equal("APR-000001", summary.GetProperty("oldestNumber").GetString());
        Assert.Equal(date.AddMinutes(1), summary.GetProperty("oldestRequestedAtUtc").GetDateTime());
        var own = await AskAsync(ownerId, tenantId, "my_submissions");
        Assert.Equal(2, own.GetProperty("totalCount").GetInt32());
        await AskAsync(account.UserId, tenantId, "my_submissions", denied: true);
    }

    [Fact]
    public async Task Approval_summary_excludes_the_submitter_and_denies_a_member_without_decision_permission()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Sin autoaprobación");
        using var owner = client;
        using var other = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, other, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await AskAsync(account.UserId, tenantId, "my_approvals", denied: true);

        var date = new DateTime(2026, 11, 27, 16, 0, 0, DateTimeKind.Utc);
        var (formId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Viaje", "VIA", 1, date);
        await FormsContractExamplesTests.SeedApprovalExamplesAsync(factory, tenantId, ownerId, memberId, formId, ids, date);

        var summary = await AskAsync(ownerId, tenantId, "my_approvals");
        Assert.Empty(summary.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("oldestNumber").ValueKind);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("oldestRequestedAtUtc").ValueKind);
    }

    internal async Task<JsonElement> AskAsync(Guid userId, Guid tenantId, string key, bool denied = false)
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(userId)))));
        await using var scope = host.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = provider.GetServices<IReadCapabilitySource>().Single(row => row.Capabilities.Any(read => read.Key == key));
        var read = source.Capabilities.Single(row => row.Key == key);
        Assert.False(read.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        var args = new CapabilityArguments(JsonSerializer.SerializeToElement(new { page = 1, pageSize = 10 }));
        var result = await source.ExecuteAsync(read, args, Ct);
        Assert.Equal(denied, result.IsFailure);
        return denied ? default : JsonSerializer.SerializeToElement(result.Value.AssistantProjection!.Data, JsonSerializerOptions.Web);
    }

    private sealed class Actor(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Business;
    }
}
