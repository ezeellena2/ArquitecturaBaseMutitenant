using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Las lecturas conservan las puertas de la pantalla y la versión del destino sin copiar integrantes ni instrucciones.</summary>
public sealed class WhatsAppReadSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Every_read_requires_business_access_its_modules_and_the_same_organization_permission_as_its_screen()
    {
        var reads = Source().Capabilities.Concat(new WhatsAppUnansweredTopicReadSource(null!).Capabilities).ToDictionary(read => read.Key);
        Check("org_whatsapp_assistants", Permissions.WhatsApp.Manage, true);
        Check("org_whatsapp_teams", Permissions.WhatsApp.Manage, false);
        Check("org_whatsapp_attention", Permissions.WhatsApp.Manage, true);
        Check("org_whatsapp_unanswered_topics", Permissions.WhatsApp.Manage, true);
        Check("org_whatsapp_settings", Permissions.Settings.Read, false);

        void Check(string key, string permission, bool assistant)
        {
            var read = reads[key];
            Assert.Equal(Access.Business, read.Access);
            Assert.Equal(CapabilityExposure.Organization, read.Exposure);
            Assert.Equal(permission, Assert.Single(read.Permissions));
            Assert.Equal(WhatsAppFeature.Key, read.Module);
            Assert.Equal<string>(assistant ? ["assistant"] : [], read.AlsoRequires);
            Assert.DoesNotContain(read.Parameters, field => field.Name is "tenantId" or "companyId" or "userId");
        }
    }

    [Fact]
    public async Task An_empty_directory_only_reads_the_requested_page_and_does_not_create_a_primary_agent()
    {
        var agents = InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.ListAsync)] = args =>
            {
                var request = Assert.IsType<ConversationAgentListRequest>(args[0]);
                Assert.Equal((2, 10, "Mesa", ConversationAgentStatus.Inactive), (request.Page, request.PageSize, request.Search, request.Status));
                return Task.FromResult(Result.Success(new PagedResult<ConversationAgentIdentity>([], 2, 10, 0)));
            },
        });
        var read = await ReadAsync(Source(agents: agents), "org_whatsapp_assistants",
            """{"page":2,"pageSize":10,"search":"Mesa","status":"Inactive"}""");

        Assert.Empty(Mcp(read.Value).GetProperty("Items").EnumerateArray());
        Assert.Equal(0, Assistant(read.Value).GetProperty("TotalCount").GetInt32());
    }

    [Fact]
    public async Task Assistant_results_are_bounded_in_both_channels_and_cannot_be_redirected_to_another_organization()
    {
        var page = new PagedResult<ConversationAgentIdentity>(
            [.. Enumerable.Range(1, 25).Select(i => new ConversationAgentIdentity(Guid.NewGuid(), $"Mesa {i}", false, true))],
            1, CapabilityLimits.PageRows, 25);
        var source = Source(agents: InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.ListAsync)] = _ => Task.FromResult(Result.Success(page)),
        }));
        var parameters = source.Capabilities.Single(read => read.Key == "org_whatsapp_assistants").Parameters;
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { tenantId = Guid.NewGuid() }), parameters));
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { companyId = Guid.NewGuid() }), parameters));
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { page = 1, pageSize = 100 }), parameters));

        var read = await ReadAsync(source, "org_whatsapp_assistants", "{}");

        foreach (var output in new[] { Mcp(read.Value), Assistant(read.Value) })
        {
            Assert.Equal(CapabilityLimits.PageRows, output.GetProperty("Items").GetArrayLength());
            Assert.Equal(25, output.GetProperty("TotalCount").GetInt32());
            Assert.True(output.GetProperty("HasNext").GetBoolean());
        }
    }

    [Fact]
    public async Task A_specific_assistant_exposes_its_own_version_and_never_falls_back_to_the_primary_for_a_foreign_id()
    {
        var assistant = new WhatsAppAgentDetailResponse(Guid.NewGuid(), "Mesa", false, true, null, [], null!, 21, null, 99, null);
        var source = Source(directory: InterfaceStub.Of<IWhatsAppAgentDirectoryService>(new()
        {
            [nameof(IWhatsAppAgentDirectoryService.GetAsync)] = args => Task.FromResult((Guid)args[0]! == assistant.Id
                ? Result.Success(assistant) : Result.Failure<WhatsAppAgentDetailResponse>(ConversationAgentErrors.NotFound)),
        }));
        var read = await ReadAsync(source, "org_whatsapp_assistants", $$"""{"assistantId":"{{assistant.Id}}"}""");

        Assert.Equal(assistant.Id, Mcp(read.Value).GetProperty("Id").GetGuid());
        Assert.Equal(99u, Mcp(read.Value).GetProperty("Version").GetUInt32());
        Assert.Equal(21u, Mcp(read.Value).GetProperty("RemovalVersion").GetUInt32());
        foreach (var output in new[] { Mcp(read.Value), Assistant(read.Value) })
        {
            Assert.Equal("Mesa", output.GetProperty("Name").GetString());
            Assert.DoesNotContain(output.EnumerateObject(), field => field.Name is "Profile" or "Cases" or "Knowledge" or "KnowledgeVersion" or "Limits");
        }
        var foreign = await ReadAsync(source, "org_whatsapp_assistants", $$"""{"assistantId":"{{Guid.NewGuid()}}"}""");
        Assert.Equal(ConversationAgentErrors.NotFound, foreign.Error);
    }

    [Fact]
    public async Task Team_page_and_detail_show_counts_without_member_names_or_ids()
    {
        var member = new WhatsAppReferenceResponse(Guid.NewGuid(), "Nombre privado");
        var team = new WhatsAppTeamResponse(Guid.NewGuid(), "Mesa", WhatsAppInbox.Customers, 1, [member.Name], 15, 42);
        var source = Source(teams: InterfaceStub.Of<IOrganizationWhatsAppTeamService>(new()
        {
            [nameof(IWhatsAppTeamService.ListAsync)] = args =>
            {
                var request = Assert.IsType<WhatsAppTeamListRequest>(args[0]);
                Assert.Equal((1, 10, team.Name), (request.Page, request.PageSize, request.Search));
                return Task.FromResult(Result.Success(new PagedResult<WhatsAppTeamResponse>([team], 1, 10, 13)));
            },
            [nameof(IWhatsAppTeamService.GetAsync)] = args =>
            {
                Assert.Equal(team.Id, args[0]);
                return Task.FromResult(Result.Success(new WhatsAppTeamDetailResponse(team.Id, team.Name, team.Inbox, [member], 15, team.Version)));
            },
        }));
        var page = await ReadAsync(source, "org_whatsapp_teams", """{"page":1,"pageSize":10,"search":"Mesa"}""");
        var detail = await ReadAsync(source, "org_whatsapp_teams", $$"""{"teamId":"{{team.Id}}"}""");

        var row = Mcp(page.Value).GetProperty("Items")[0];
        Assert.Equal(team.Id, row.GetProperty("Id").GetGuid());
        Assert.Equal(team.Version, row.GetProperty("Version").GetUInt32());
        Assert.Equal(team.Version, Mcp(detail.Value).GetProperty("Version").GetUInt32());
        Assert.True(Assistant(page.Value).GetProperty("HasNext").GetBoolean());
        Assert.Equal(1, Assistant(detail.Value).GetProperty("MemberCount").GetInt32());
        foreach (var output in new[] { Mcp(page.Value), Mcp(detail.Value), Assistant(page.Value), Assistant(detail.Value) })
        {
            Assert.DoesNotContain(member.Id.ToString(), output.GetRawText());
            Assert.DoesNotContain(member.Name, output.GetRawText());
        }
    }

    [Fact]
    public async Task Attention_targets_the_current_organization_and_compares_versions_across_wraparound_like_the_action()
    {
        var settings = new WhatsAppAttentionSettings(new(WhatsAppAttentionMode.Person, WhatsAppAttentionReturnRule.Never, null, uint.MaxValue),
            new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Idle, 15, 2));
        var tenant = new FakeTenantContext { TenantId = Guid.NewGuid(), TenantKind = TenantKind.Business };
        var source = Source(tenant: tenant, attention: InterfaceStub.Of<IWhatsAppAttentionService>(new()
        {
            [nameof(IWhatsAppAttentionService.GetAsync)] = _ => Task.FromResult(Result.Success(settings)),
        }));

        var read = await ReadAsync(source, "org_whatsapp_attention", "{}");

        Assert.Equal(tenant.TenantId, Mcp(read.Value).GetProperty("Id").GetGuid());
        Assert.Equal(2u, Mcp(read.Value).GetProperty("Version").GetUInt32());
        Assert.Equal(15, Assistant(read.Value).GetProperty("Internal").GetProperty("IdleMinutes").GetInt32());
        Assert.False(Assistant(read.Value).TryGetProperty("Id", out _));
        tenant.TenantId = null;
        Assert.Equal(TenantErrors.NotFound, (await ReadAsync(source, "org_whatsapp_attention", "{}")).Error);
    }

    [Fact]
    public async Task Retention_uses_organization_settings()
    {
        var settings = new WhatsAppOrganizationSettingsResponse(7, 30, 3, 4, 12);
        var source = Source(settings: InterfaceStub.Of<IWhatsAppSettingsService>(new()
        {
            [nameof(IWhatsAppSettingsService.GetAsync)] = _ => Task.FromResult(Result.Success(settings)),
        }));

        var read = await ReadAsync(source, "org_whatsapp_settings", "{}");

        Assert.Equal(7, Assistant(read.Value).GetProperty("ChatRetentionDays").GetInt32());
        Assert.Equal(4, Mcp(read.Value).GetProperty("FlowSessionHours").GetInt32());
    }

    private static Task<Result<CapabilityData>> ReadAsync(WhatsAppReadSource source, string key, string json)
    {
        var capability = source.Capabilities.Single(read => read.Key == key);
        var arguments = JsonSerializer.Deserialize<JsonElement>(json);
        Assert.True(CapabilityArguments.IsValid(arguments, capability.Parameters));
        return source.ExecuteAsync(capability, new(arguments), Ct);
    }

    private static JsonElement Mcp(CapabilityData read) => JsonSerializer.SerializeToElement<object>(read).GetProperty("Value");

    private static JsonElement Assistant(CapabilityData read) => JsonSerializer.SerializeToElement(read.AssistantProjection!.Data);

    private static WhatsAppReadSource Source(IConversationAgentReader? agents = null, IWhatsAppAgentDirectoryService? directory = null,
        IOrganizationWhatsAppTeamService? teams = null, IWhatsAppAttentionService? attention = null, IWhatsAppSettingsService? settings = null,
        FakeTenantContext? tenant = null) => new(agents!, directory!, teams!, attention!, settings!, tenant!);
}
