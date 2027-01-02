using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Revisión de la base de la 12: cada comprobación del Asistente en Business (la puerta <c>assistant.use</c> y los permisos
/// de la herramienta) lee cada proyección de permisos una sola vez, con las mismas respuestas que las preguntas sueltas.
/// </summary>
public sealed class AssistantAccessPolicyTests
{
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly Guid MemberCompany = Guid.CreateVersion7();
    private static readonly Guid OtherCompany = Guid.CreateVersion7();
    private static readonly Guid InactiveCompany = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Discovery_reads_permissions_once_per_list_and_never_authorizes_a_later_call()
    {
        var grants = new List<string> { Permissions.Assistant.Use, Permissions.Roles.Read };
        var cache = new CountingPermissionCache(grants,
            new Dictionary<Guid, IReadOnlyList<string>> { [MemberCompany] = [Permissions.Company.Members.Manage] });
        var enabled = true;
        var features = Stub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = _ => Task.FromResult(enabled) });
        var invoker = new CapabilityInvoker(new AssistantCapabilityCaller(Policy(cache), features), null!);
        ReadCapability[] capabilities =
        [
            new("any", 1, null, [], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
            new("role", 1, Access.Business, [Permissions.Roles.Read], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.roles" },
            new("company", 1, Access.Business, [Permissions.Company.Members.Manage], "forms", []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.companies.members" },
            new("both", 1, Access.Business, [Permissions.Roles.Read, Permissions.Audit.Read], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
            new("wrong", 1, Access.Consumer, [], null, []) { Exposure = CapabilityExposure.Person, Routes = [], Screen = "personal.home" },
            new("off", 1, Access.Business, [], null, [], () => false) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
        ];
        var source = Stub.Of<IReadCapabilitySource>(new() { ["get_Capabilities"] = _ => capabilities });
        var catalog = new AssistantToolCatalog([source], invoker);

        Assert.Equal(["any", "role", "company"], (await catalog.ListAsync(Ct)).Select(tool => tool.Key));
        Assert.Equal((1, 1), (cache.OrganizationReads, cache.CompanyReads));

        grants.Remove(Permissions.Roles.Read);
        enabled = false;
        Assert.False(await catalog.Find("role")!.IsAvailableAsync(Ct));
        Assert.False(await catalog.Find("company")!.IsAvailableAsync(Ct));
        Assert.Equal(["any"], (await catalog.ListAsync(Ct)).Select(tool => tool.Key));
        grants.Clear();
        Assert.Empty(await catalog.ListAsync(Ct));
    }

    [Theory]
    [InlineData("unaccepted")]
    [InlineData("changed-notice")]
    [InlineData("changed-tenant")]
    [InlineData("disabled")]
    [InlineData("legal")]
    public async Task Business_discovery_discards_the_list_if_the_gate_changes(string change)
    {
        var cache = new CountingPermissionCache([Permissions.Assistant.Use], new Dictionary<Guid, IReadOnlyList<string>>());
        var tenant = new FakeTenantContext { TenantId = TenantId, TenantKind = TenantKind.Business };
        var version = "first";
        var notice = Stub.Of<IAssistantNoticeReader>(new()
        {
            ["get_CurrentVersion"] = _ => version,
            ["ExistsAsync"] = _ =>
            {
                if (change == "changed-notice") version = "next";
                if (change == "changed-tenant") tenant.TenantId = Guid.NewGuid();
                return Task.FromResult(change != "unaccepted");
            },
        });
        var policy = Policy(cache, context: tenant, notice: notice, enabled: change != "disabled", legal: change != "legal");
        var invoker = new CapabilityInvoker(new AssistantCapabilityCaller(policy, null!), null!);
        ReadCapability[] candidates =
        [
            new("any", 1, null, [], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
            new("org", 1, Access.Business, [], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
        ];
        Assert.Empty(await invoker.ListAvailableAsync(candidates, item => item, Ct));
    }

    // La organización le da roles.read y company.members.read; la empresa donde es miembro, company.members.manage.
    [Theory]
    [InlineData(Permissions.Roles.Read, null, true)]
    [InlineData(Permissions.Audit.Read, null, false)]
    [InlineData(Permissions.Company.Members.Manage, null, true)]
    [InlineData(Permissions.Company.Members.Manage, "member", true)]
    [InlineData(Permissions.Company.Members.Manage, "other", false)]
    [InlineData(Permissions.Company.Members.Read, "other", true)]
    [InlineData(Permissions.Company.Members.Read, "inactive", false)]
    public async Task A_business_check_reads_each_permission_projection_once(string permission, string? company,
        bool allowed)
    {
        var cache = new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Roles.Read, Permissions.Company.Members.Read],
            new Dictionary<Guid, IReadOnlyList<string>> { [MemberCompany] = [Permissions.Company.Members.Manage] });
        Guid? companyId = company switch
        {
            "member" => MemberCompany,
            "other" => OtherCompany,
            "inactive" => InactiveCompany,
            _ => null,
        };

        Assert.Equal(allowed, await Policy(cache).CanUseAsync(Access.Business, [permission], companyId, Ct));
        Assert.Equal((1, 1), (cache.OrganizationReads, cache.CompanyReads));
    }

    // assistant.use también llega desde una empresa (OrganizationProjectedFromCompany): la puerta lo ve en la misma lectura.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_gate_sees_a_use_projected_from_a_company_in_the_same_read(bool projected)
    {
        var cache = new CountingPermissionCache([Permissions.Roles.Read], new Dictionary<Guid, IReadOnlyList<string>>
        {
            [MemberCompany] = projected ? [Permissions.Assistant.Use] : [Permissions.Company.Members.Manage],
        });

        Assert.Equal(projected, await Policy(cache).CanUseAsync(Access.Business, [Permissions.Roles.Read], null, Ct));
        Assert.Equal((1, 1), (cache.OrganizationReads, cache.CompanyReads));
    }

    /// <summary>
    /// Lo que una respuesta ya consultó se vuelve a mirar en cada guardado de su texto: con las reglas de siempre y una sola lectura de
    /// permisos para todo, no una por consulta.
    /// </summary>
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("assistant use", false)]
    [InlineData("nothing without queries", true)]
    [InlineData("assistant use without queries", false)]
    [InlineData("a permission", false)]
    [InlineData("one of the two companies", false)]
    [InlineData("the module", false)]
    [InlineData("one of two alternatives", true)]
    public async Task What_an_answer_consulted_is_checked_again_with_a_single_read(string lost, bool allowed)
    {
        var organization = new List<string> { Permissions.Assistant.Use, Permissions.Roles.Read, Permissions.Companies.Read, Permissions.Forms.Read };
        var companies = new Dictionary<Guid, IReadOnlyList<string>>
        {
            [MemberCompany] = [Permissions.Company.Members.Read],
            [OtherCompany] = [Permissions.Company.Members.Read],
        };
        var both = new HashSet<Guid> { MemberCompany, OtherCompany };
        AssistantReadRequirement[] consulted =
        [
            new([Permissions.Roles.Read], [], null, new HashSet<Guid>()),
            new([Permissions.Company.Members.Read], [], null, new HashSet<Guid> { MemberCompany }),
            new([Permissions.Company.Members.Read], [], null, both),
            new([], [Permissions.Companies.Read, Permissions.Company.Members.Read], null, new HashSet<Guid> { OtherCompany }),
            new([Permissions.Forms.Read], [], "forms", new HashSet<Guid>()),
        ];
        if (lost is "nothing without queries" or "assistant use without queries") consulted = [];
        if (lost is "assistant use" or "assistant use without queries") organization.Remove(Permissions.Assistant.Use);
        if (lost == "a permission") organization.Remove(Permissions.Roles.Read);
        if (lost == "one of the two companies") companies.Remove(OtherCompany);
        if (lost == "one of two alternatives") organization.Remove(Permissions.Companies.Read);
        var cache = new CountingPermissionCache(organization, companies);

        Assert.Equal(allowed, await Policy(cache, formsEnabled: lost != "the module").StillMeetsAsync(consulted, Ct));
        // Con el módulo apagado ni llega a mirarlos.
        var reads = lost == "the module" ? 0 : 1;
        Assert.Equal((reads, reads), (cache.OrganizationReads, cache.CompanyReads));
    }

    /// <summary>
    /// Un reporte que sumó toda la organización (sin empresas anotadas) se corta si a la persona le queda el permiso solo en algunas;
    /// lo que nombró una empresa que conserva, no. Perderlo del todo corta los dos.
    /// </summary>
    [Fact]
    public async Task A_report_of_the_whole_organization_is_not_covered_by_some_of_its_companies()
    {
        AssistantReadRequirement whole = new([Permissions.Company.Members.Read], [], null, null);
        AssistantReadRequirement named = whole with { CompanyIds = new HashSet<Guid> { MemberCompany } };
        var none = new Dictionary<Guid, IReadOnlyList<string>>();
        var some = new Dictionary<Guid, IReadOnlyList<string>> { [MemberCompany] = [Permissions.Company.Members.Read] };
        var everywhere = Policy(new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Company.Members.Read], none));
        var somewhere = Policy(new CountingPermissionCache([Permissions.Assistant.Use], some));
        var nowhere = Policy(new CountingPermissionCache([Permissions.Assistant.Use], none));

        Assert.True(await everywhere.StillMeetsAsync([whole, named], Ct));
        Assert.False(await somewhere.StillMeetsAsync([whole], Ct));
        Assert.True(await somewhere.StillMeetsAsync([named], Ct));
        Assert.False(await nowhere.StillMeetsAsync([named], Ct));
    }

    [Fact]
    public void AssistantCapabilityCaller_preserves_channel_from_execution_actor_context()
    {
        var actor = new ExecutionActor(Guid.CreateVersion7(), Access.Business, TenantId, "es-AR", "America/Argentina/Buenos_Aires")
        {
            Channel = CapabilityChannel.WhatsApp,
        };
        var whatsappContext = Stub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => actor });
        var caller = new AssistantCapabilityCaller(null!, null!, whatsappContext);

        Assert.Equal(CapabilityChannel.WhatsApp, caller.Channel);

        var emptyContext = Stub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => null });
        var defaultCaller = new AssistantCapabilityCaller(null!, null!, emptyContext);
        Assert.Equal(CapabilityChannel.Assistant, defaultCaller.Channel);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task The_forms_settings_link_requires_the_module_and_read_permission(bool formsEnabled, bool canRead, bool available)
    {
        string[] permissions = canRead ? [Permissions.Assistant.Use, Permissions.Forms.Read] : [Permissions.Assistant.Use];
        var cache = new CountingPermissionCache(permissions, new Dictionary<Guid, IReadOnlyList<string>>());
        var access = Policy(cache, formsEnabled);
        var policy = new AssistantConversationPolicy(null!, null!, null!, null!, access, null!, null!, null!);
        var link = new AssistantLinkResponse(AssistantRouteKey.BusinessFormSettings, new(null, null, null, null, null),
            new(null, null, null, null), "test");

        var result = await policy.AuthorizeLinksAsync([link], Ct);

        Assert.Equal(available, result.IsSuccess);
    }

    [Theory]
    [InlineData(AssistantAuthoringKind.Form, Permissions.Forms.Manage, true, true)]
    [InlineData(AssistantAuthoringKind.Catalog, Permissions.Forms.CatalogsManage, true, true)]
    [InlineData(AssistantAuthoringKind.Form, Permissions.Forms.CatalogsManage, true, false)]
    [InlineData(AssistantAuthoringKind.Catalog, Permissions.Forms.Manage, true, false)]
    [InlineData(AssistantAuthoringKind.Form, Permissions.Forms.Manage, false, false)]
    public async Task Explicit_authoring_uses_live_permission_and_only_offers_the_requested_kind(
        AssistantAuthoringKind kind, string granted, bool formsEnabled, bool allowed)
    {
        var permissions = allowed ? new[] { Permissions.Assistant.Use, granted, Permissions.Forms.Manage,
            Permissions.Forms.CatalogsManage, Permissions.Forms.Read } : [Permissions.Assistant.Use, granted];
        var access = Policy(new CountingPermissionCache(permissions, new Dictionary<Guid, IReadOnlyList<string>>()), formsEnabled);
        var qualified = new AssistantRuntimeConfiguration(default, null!, null!, default, 1, null, 1);
        var config = allowed ? new Dictionary<string, Func<object?[], object?>>
        {
            ["ResolveAuthoringAsync"] = _ => Task.FromResult(Result.Success(qualified)),
        } : [];
        var admission = new AssistantAuthoringAdmissionPolicy(Stub.Of<IAssistantAttachmentRepository>(new()),
            new AssistantAuthoringTools(null!, access), Stub.Of<IAssistantConfigurationPolicy>(config), null!);
        var actor = new ExecutionActor(UserId, Access.Business, TenantId, "es-AR", "America/Argentina/Buenos_Aires");

        var result = await admission.ResolveAsync(actor, Guid.NewGuid(), [], kind, Ct);

        Assert.Equal(allowed, result.IsSuccess);
        if (allowed)
        {
            var offer = Assert.IsType<AssistantAuthoringAdmission>(result.Value);
            Assert.Same(qualified, offer.Configuration);
            Assert.Contains(AssistantAuthoringTools.ReadForms, offer.Keys);
            Assert.Equal(kind == AssistantAuthoringKind.Form, offer.Keys.Contains(AssistantAuthoringTools.ProposeForm));
            Assert.Equal(kind == AssistantAuthoringKind.Catalog, offer.Keys.Contains(AssistantAuthoringTools.ProposeCatalog));
        }
        else Assert.Equal(AccessErrors.Wrong, result.Error);
    }

    [Fact]
    public async Task A_message_without_intent_and_a_personal_authoring_request_do_not_resolve_an_authoring_model()
    {
        var admission = new AssistantAuthoringAdmissionPolicy(Stub.Of<IAssistantAttachmentRepository>(new()), null!,
            Stub.Of<IAssistantConfigurationPolicy>(new()), null!);
        var actor = new ExecutionActor(UserId, Access.Consumer, TenantId, "es-AR", "America/Argentina/Buenos_Aires");
        var id = Guid.NewGuid();

        var regular = await admission.ResolveAsync(actor, id, [], null, Ct);
        var explicitAuthoring = await admission.ResolveAsync(actor, id, [], AssistantAuthoringKind.Form, Ct);

        Assert.True(regular.IsSuccess);
        Assert.Null(regular.Value);
        Assert.Equal(AccessErrors.Wrong, explicitAuthoring.Error);
    }

    [Theory]
    [InlineData(false, Access.Business, false)]
    [InlineData(true, Access.Consumer, false)]
    [InlineData(true, Access.Business, true)]
    public async Task The_natural_authoring_tool_is_only_offered_for_the_enabled_business_writer(bool enabled, Access access, bool offered)
    {
        var permissions = new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Forms.Manage], new Dictionary<Guid, IReadOnlyList<string>>());
        var policy = new AssistantHomeAuthoringPolicy(new AssistantAuthoringTools(null!, Policy(permissions)), null!, null!, null!,
            Options.Create(new AssistantOptions { Authoring = new() { HomeHandoffWritesEnabled = enabled, ProviderModelId = "qualified" } }));
        var actor = new ExecutionActor(UserId, access, TenantId, "es-AR", "America/Argentina/Buenos_Aires");

        var keys = await policy.OfferAsync(actor, Ct);

        Assert.Equal(offered, keys.Contains(AssistantAuthoringTools.ProposeForm));
        Assert.DoesNotContain(AssistantAuthoringTools.ProposeCatalog, keys);
    }

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, true)]
    public async Task Home_authoring_uses_the_effective_model_even_before_the_first_save(
        bool stored, bool startup, bool resolves, bool offered)
    {
        var current = new AssistantOperationsResponse { HasStoredPolicy = stored };
        var policy = Home(() => current, () => resolves, startup);

        var keys = await policy.OfferAsync(new(UserId, Access.Business, TenantId, "es-AR", "America/Argentina/Buenos_Aires"), Ct);

        Assert.Equal(offered, keys.Contains(AssistantAuthoringTools.ProposeForm));
    }

    [Fact]
    public async Task New_authoring_offers_observe_the_first_save_and_later_changes_without_reconstructing_options()
    {
        var current = AssistantOperationsResponse.Default;
        var resolves = true;
        var policy = Home(() => current, () => resolves, startup: false);
        var actor = new ExecutionActor(UserId, Access.Business, TenantId, "es-AR", "America/Argentina/Buenos_Aires");
        Assert.Contains(AssistantAuthoringTools.ProposeForm, await policy.OfferAsync(actor, Ct));

        current = new() { HasStoredPolicy = true };
        Assert.Contains(AssistantAuthoringTools.ProposeForm, await policy.OfferAsync(actor, Ct));

        resolves = false;
        Assert.Empty(await policy.OfferAsync(actor, Ct));
    }

    private static AssistantHomeAuthoringPolicy Home(Func<AssistantOperationsResponse> current, Func<bool> resolves, bool startup)
    {
        var permissions = new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Forms.Manage], new Dictionary<Guid, IReadOnlyList<string>>());
        var configuration = Stub.Of<IAssistantConfigurationPolicy>(new()
        {
            ["ResolveAuthoringAsync"] = _ => Task.FromResult(resolves()
                ? Result.Success(new AssistantRuntimeConfiguration(default, null!, null!, default, 1, null, 1))
                : AssistantErrors.ModelNotAllowed),
        });
        var reader = Stub.Of<IAssistantOperationsReader>(new()
        {
            [nameof(IAssistantOperationsReader.ReadAsync)] = _ => Task.FromResult(current()),
        });
        var authoring = startup ? new AssistantAuthoringOptions { HomeHandoffWritesEnabled = true, ProviderModelId = "qualified" } : new();
        return new(new AssistantAuthoringTools(null!, Policy(permissions)), configuration, null!, null!,
            Options.Create(new AssistantOptions { Authoring = authoring }), operations: reader);
    }

    [Fact]
    public async Task A_change_request_uses_the_latest_sealed_draft_and_stops_if_access_to_it_is_revoked()
    {
        var permissions = new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Forms.Manage], new Dictionary<Guid, IReadOnlyList<string>>());
        var now = new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Utc);
        var conversation = Guid.NewGuid();
        var turn = AssistantTurn.Create(conversation, now);
        var previous = Guid.NewGuid();
        var old = Guid.NewGuid();
        turn.CaptureContext([old, previous]);
        turn.OfferActions(AssistantHomeAuthoringTool.Seal([AssistantAuthoringTools.ProposeForm]).ToArray());
        var draft = JsonSerializer.SerializeToElement(new { name = "Recepción de mercadería" });
        var content = AssistantTurnJson.Serialize(new StructuredAuthoringDraft(StructuredAuthoringKind.Form, draft, draft));
        var olderProposal = AssistantProposal.CreateAuthoring(Guid.NewGuid(), conversation, old, UserId, AssistantProposal.FormKind, content, now.AddMinutes(-1));
        var current = AssistantProposal.CreateAuthoring(Guid.NewGuid(), conversation, previous, UserId, AssistantProposal.FormKind, content, now);
        var repo = Stub.Of<IAssistantProposalRepository>(new()
        {
            ["ListByMessagesAsync"] = arguments =>
            {
                Assert.Equal(UserId, arguments[0]);
                Assert.Equal(conversation, arguments[2]);
                Assert.Equal<Guid>([old, previous], Assert.IsAssignableFrom<IReadOnlyList<Guid>>(arguments[3]));
                return Task.FromResult<IReadOnlyList<AssistantProposalBase>>([current, olderProposal]);
            },
            ["FindAsync"] = arguments =>
            {
                Assert.Equal(current.Id, arguments[2]);
                return Task.FromResult<AssistantProposalBase?>(current);
            },
        });
        var visible = true;
        var forms = Stub.Of<IStructuredAuthoring>(new()
        {
            ["InspectAsync"] = _ => Task.FromResult<IReadOnlyList<StructuredAuthoringAvailability>>(
                [new(current.Id, Unavailable: visible ? null : StructuredAuthoringUnavailable.Permission)]),
        });
        var effort = AssistantEffort.Low;
        var usd = new Money(1m, CurrencyCode.Create("USD").Value);
        var model = new AssistantModelPriceResponse(Guid.NewGuid(), "Calificado", AssistantProvider.Anthropic, "qualified", usd, usd, true, 0, null);
        var config = new AssistantRuntimeConfiguration(AssistantMode.PlatformKey, model, null!, effort, 1, null, 1);
        var policy = new AssistantHomeAuthoringPolicy(new AssistantAuthoringTools(null!, Policy(permissions)),
            Stub.Of<IAssistantConfigurationPolicy>(new() { ["ResolveAuthoringAsync"] = _ => Task.FromResult(Result.Success(config)) }),
            repo, new AssistantProposalHistoryBuilder(repo, forms), Options.Create(new AssistantOptions()));
        var work = AssistantTurnWork.Create(turn.Id, UserId, Access.Business, TenantId, TenantKind.Business, "es-AR",
            "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "ordinary", "Low", AssistantKeyFunding.PlatformKey,
            now, now.AddMinutes(4), offersAuthoringHandoff: true);

        var selected = await policy.ChooseAsync(turn, work, AssistantHomeAuthoringKind.Continue, Ct);

        Assert.True(selected.IsSuccess);
        Assert.Equal(current.Id, selected.Value.Handoff.PreviousProposalId);
        Assert.Equal(model.Id, selected.Value.Handoff.ModelId);
        visible = false;
        var revoked = await policy.ChooseAsync(turn, work, AssistantHomeAuthoringKind.Continue, Ct);
        Assert.Equal(AccessErrors.Wrong, revoked.Error);
    }

    [Fact]
    public async Task A_catalog_read_revoked_during_the_query_does_not_return_private_tool_data()
    {
        var granted = new List<string> { Permissions.Assistant.Use, Permissions.Forms.Manage, Permissions.Forms.CatalogsRead };
        var permissions = new CountingPermissionCache(granted, new Dictionary<Guid, IReadOnlyList<string>>());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Result<StructuredAuthoringSnapshot>> ReadAsync()
        {
            entered.SetResult();
            await release.Task.WaitAsync(Ct);
            return new StructuredAuthoringSnapshot(JsonSerializer.SerializeToElement(new { name = "Catálogo reservado" }), false);
        }
        var port = Stub.Of<IStructuredAuthoring>(new() { ["ReadAsync"] = _ => ReadAsync() });
        var tools = new AssistantAuthoringTools(new WithAuthoringPort(port), Policy(permissions));
        var builder = new AssistantTurnToolBuilder(null!, null!, null!, null!, null!, tools, null!, null!);
        var keys = new HashSet<string>(StringComparer.Ordinal) { AssistantAuthoringTools.ReadCatalogs, AssistantAuthoringTools.ProposeForm };
        var request = new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.User, "Armá un formulario",
            AssistantMessageStatus.Complete, new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Utc), 1, [], [], null);
        var turn = new AssistantSealedAuthoringTurn(Guid.NewGuid(), request, keys, false);
        var running = builder.ExecuteAuthoringAsync(AssistantAuthoringTools.ReadCatalogs,
            JsonSerializer.SerializeToElement(new { page = 1 }), turn, Ct);
        await entered.Task.WaitAsync(Ct);

        Assert.True(granted.Remove(Permissions.Forms.CatalogsRead));
        release.SetResult();
        var result = await running;

        Assert.Equal(AssistantErrors.QuickQueryNotAvailable, result.Error);
        Assert.False(await builder.CanForwardAuthoringAsync(keys, turn, Ct));
        Assert.True(await builder.CanForwardAuthoringAsync(new HashSet<string>(StringComparer.Ordinal) { AssistantAuthoringTools.ProposeForm }, turn, Ct));
    }

    /// <summary>
    /// Por WhatsApp solo se consultan y se preparan formularios y catálogos. Las carpetas quedan para la app, también con todos los permisos y
    /// aunque el modelo pida la herramienta por su nombre.
    /// </summary>
    [Theory]
    [InlineData(FormFolderReadSource.ListFolders)]
    [InlineData(FormFolderReadSource.GetFolder)]
    [InlineData(FormFolderReadSource.Menu)]
    [InlineData(AssistantActionTools.ProposeKey)]
    public async Task From_whatsapp_folders_are_neither_read_nor_changed(string tool)
    {
        var permissions = new CountingPermissionCache([Permissions.Assistant.Use, .. FormFolderAccessPolicy.OptionPermissions],
            new Dictionary<Guid, IReadOnlyList<string>>());
        var channel = new AssistantChannelAuthoringToolInvoker(new AssistantAuthoringTools(null!, Policy(permissions)), null!, null!);
        var asked = new FunctionCallContent("test", tool, new Dictionary<string, object?>());

        var result = await channel.ExecuteAsync(asked, new HashSet<string>(StringComparer.Ordinal) { tool }, null, Ct);

        Assert.Equal(AssistantErrors.QuickQueryNotAvailable, result.Error);
    }

    [Fact]
    public async Task Revoking_form_management_during_save_does_not_archive_the_previous_proposal()
    {
        var granted = new List<string> { Permissions.Assistant.Use, Permissions.Forms.Manage };
        var access = Policy(new CountingPermissionCache(granted, new Dictionary<Guid, IReadOnlyList<string>>()));
        var now = new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Utc);
        var turn = AssistantTurn.Create(Guid.NewGuid(), now);
        turn.Bind(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var json = JsonSerializer.SerializeToElement(new { name = "Formulario propio" });
        var draft = new StructuredAuthoringDraft(StructuredAuthoringKind.Form, json, json);
        var previous = AssistantProposal.CreateAuthoring(Guid.NewGuid(), turn.ConversationId, Guid.NewGuid(), UserId, AssistantProposal.FormKind,
            AssistantTurnJson.Serialize(draft), now);
        var repo = Stub.Of<IAssistantProposalRepository>(new()
        {
            ["ExistsForMessageAsync"] = _ => Task.FromResult(false),
            ["LockNewAsync"] = _ => Task.FromResult<IReadOnlyList<AssistantProposalBase>>([previous]),
        });
        var forms = Stub.Of<IStructuredAuthoring>(new()
        {
            ["GetOutcomesAsync"] = _ =>
            {
                Assert.True(granted.Remove(Permissions.Forms.Manage));
                return Task.FromResult(Result.Success<IReadOnlyList<StructuredAuthoringOutcome>>([]));
            },
        });
        var user = Stub.Of<ICurrentUser>(new() { ["get_Access"] = _ => (Access?)Access.Business, ["get_UserId"] = _ => (Guid?)UserId });
        var turns = Stub.Of<IAssistantTurnRepository>(new() { ["GetWorkAsync"] = _ => Task.FromResult<AssistantTurnWork?>(null) });
        var writer = new AssistantProposalWriter(repo, user, forms, null!, new FakeTimeProvider(now), access, turns, null!);

        var result = await writer.SaveAuthoringAsync(turn, Guid.NewGuid(), draft, Ct);

        Assert.Equal(AccessErrors.Wrong, result.Error);
        Assert.Equal(AssistantProposalStatus.New, previous.State);
    }

    [Theory]
    [InlineData(StructuredAuthoringKind.Form, Permissions.Forms.Manage, false, true)]
    [InlineData(StructuredAuthoringKind.Catalog, Permissions.Forms.CatalogsManage, false, true)]
    [InlineData(StructuredAuthoringKind.CatalogImport, Permissions.Forms.CatalogsManage, false, false)]
    [InlineData(StructuredAuthoringKind.CatalogImport, Permissions.Forms.CatalogsManage, true, true)]
    public void An_owned_draft_requires_management_and_an_existing_import_also_requires_reading(StructuredAuthoringKind kind,
        string management, bool readExistingCatalog, bool allowed)
    {
        string[] permissions = readExistingCatalog ? [management, Permissions.Forms.CatalogsRead] : [management];
        Assert.Equal(allowed, FormAuthoringGuard.CanUseOwnProposal(permissions, kind));
    }

    private sealed class WithAuthoringPort(IStructuredAuthoring port) : ICapabilityReadOnlyScope
    {
        public Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work, CancellationToken ct)
            where TService : notnull => work(Assert.IsAssignableFrom<TService>(port), ct);

        public bool IsStatementTimeout(Exception exception) => false;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_catalog_correction_reads_only_the_original_attachment_of_the_current_sealed_proposal(bool attachmentRelinked)
    {
        var permissions = new CountingPermissionCache([Permissions.Assistant.Use, Permissions.Forms.CatalogsManage],
            new Dictionary<Guid, IReadOnlyList<string>>());
        var now = new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Utc);
        var conversationId = Guid.NewGuid();
        var turn = AssistantTurn.Create(conversationId, now);
        var original = Guid.NewGuid();
        var previous = Guid.NewGuid();
        var attachment = Guid.NewGuid();
        turn.CaptureContext([original, previous]);
        var json = JsonSerializer.SerializeToElement(new { name = "Proveedores" });
        var catalog = Guid.NewGuid();
        var draft = new StructuredAuthoringDraft(StructuredAuthoringKind.CatalogImport, json, json, catalog)
        {
            SpreadsheetAttachmentId = attachment,
            SpreadsheetMessageId = original,
        };
        var proposal = AssistantProposal.CreateAuthoring(Guid.NewGuid(), conversationId, previous, UserId, AssistantProposal.CatalogImportKind,
            AssistantTurnJson.Serialize(draft), now);
        var repo = Stub.Of<IAssistantProposalRepository>(new() { ["FindAsync"] = _ => Task.FromResult<AssistantProposalBase?>(proposal) });
        var files = Stub.Of<IAssistantAttachmentRepository>(new()
        {
            ["GetAsync"] = args =>
            {
                Assert.Equal(UserId, args[0]);
                Assert.Equal(Access.Business, args[1]);
                Assert.Equal(conversationId, args[2]);
                Assert.Equal(attachment, args[3]);
                return Task.FromResult<AssistantAttachmentRow?>(new(attachment, conversationId,
                    attachmentRelinked ? Guid.NewGuid() : original, "proveedores.xlsx",
                    ArquitecturaBaseMultitenant.Domain.Common.FileMediaTypes.ExcelOpenXml, "fixture", 10, 1));
            },
        });
        var forms = Stub.Of<IStructuredAuthoring>(new()
        {
            ["InspectAsync"] = _ => Task.FromResult<IReadOnlyList<StructuredAuthoringAvailability>>([new(proposal.Id)]),
        });
        var policy = new AssistantHomeAuthoringPolicy(new AssistantAuthoringTools(null!, Policy(permissions)), null!,
            repo, new AssistantProposalHistoryBuilder(repo, forms), Options.Create(new AssistantOptions()), files);
        var work = AssistantTurnWork.Create(turn.Id, UserId, Access.Business, TenantId, TenantKind.Business, "es-AR",
            "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "ordinary", "Low", AssistantKeyFunding.PlatformKey,
            now, now.AddMinutes(4), offersAuthoringHandoff: true);
        var lease = Guid.NewGuid();
        Assert.True(work.Claim(lease, now, TimeSpan.FromSeconds(45)));
        work.BeginCall(1);
        work.EndCall();
        Assert.True(work.TrySealAuthoringHandoff(new(AssistantHomeAuthoringKind.Continue, proposal.Id, Guid.NewGuid(), "qualified", "Low"),
            lease, 1, now));

        var source = await policy.ReadSpreadsheetSourceAsync(turn, work, Ct);

        if (attachmentRelinked) Assert.Equal(AssistantErrors.AttachmentNotFound, source.Error);
        else Assert.Equal(new AssistantContinuedSpreadsheet(attachment, original), source.Value);
    }

    private static AssistantAccessPolicy Policy(CountingPermissionCache cache, bool formsEnabled = true,
        FakeTenantContext? context = null, IAssistantNoticeReader? notice = null, bool enabled = true, bool legal = true)
    {
        var tenant = context ?? new FakeTenantContext { TenantId = TenantId, TenantKind = TenantKind.Business };
        var permissions = new PermissionService(cache, tenant, new CompanyActivityReader(MemberCompany, OtherCompany),
            new FakeTimeProvider(), NullLogger<PermissionService>.Instance);
        var user = Stub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => (Guid?)UserId,
            ["get_Access"] = _ => (Access?)Access.Business,
        });
        var session = new AssistantSessionPolicy(user, tenant,
            Stub.Of<IActiveSessionReader>(new()
            {
                ["IsActiveAsync"] = args => Task.FromResult((Guid)args[0]! == UserId && (Access)args[1]! == Access.Business
                    && (Guid?)args[2] == TenantId && (TenantKind?)args[3] == TenantKind.Business),
            }),
            Stub.Of<ILegalAcceptanceService>(new()
            {
                ["GetPendingAsync"] = _ => Task.FromResult(legal ? Result.Success<IReadOnlyList<PendingLegalDocumentResponse>>([])
                    : Result.Failure<IReadOnlyList<PendingLegalDocumentResponse>>(AssistantErrors.NoticeAcceptanceRequired)),
            }));
        return new AssistantAccessPolicy(user, session,
            Stub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = arguments => Task.FromResult(enabled && ((string?)arguments[0] != "forms" || formsEnabled)) }), permissions,
            Stub.Of<IPlatformPermissionService>(new()), notice ?? Stub.Of<IAssistantNoticeReader>(new()
            {
                ["get_CurrentVersion"] = _ => "fixture",
                ["ExistsAsync"] = _ => Task.FromResult(true),
            }));
    }

    /// <summary>Responde solo los miembros dados, por nombre; cualquier otro es una lectura que la prueba no espera.</summary>
    public class Stub : DispatchProxy
    {
        private Dictionary<string, Func<object?[], object?>> _answers = [];

        internal static T Of<T>(Dictionary<string, Func<object?[], object?>> answers) where T : class
        {
            var proxy = Create<T, Stub>();
            ((Stub)(object)proxy)._answers = answers;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod is not null && _answers.TryGetValue(targetMethod.Name, out var answer)
                ? answer(args ?? [])
                : throw new NotSupportedException(targetMethod?.Name);
    }
}
