using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

public sealed class McpCapabilityCatalogTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Credential = Guid.NewGuid();
    private static readonly IReadOnlyList<string> OrganizationGrant = ["users.read"];

    [Fact]
    public async Task Listing_reuses_one_projection_and_execution_checks_live_permissions_before_and_after_reading()
    {
        var permissions = new CountingPermissions(Projection(includeCompany: true));
        var source = new Source();
        var caller = new IntegrationCapabilityCaller(new CurrentIntegration(), permissions, new Companies(), new Features());
        var catalog = new McpCapabilityCatalog([source], new ReportQueryPolicy([new Dataset()]), caller,
            new ReadOnly(source), [], [], new Help());
        var ct = TestContext.Current.CancellationToken;

        var listed = await catalog.ListAsync(ct);
        Assert.Equal(1, permissions.Reads);
        Assert.Contains(listed, entry => entry.Tool.Name == "org_users_v1");
        Assert.Contains(listed, entry => entry.Tool.Name == "organization_audit_v1");
        Assert.Contains(listed, entry => entry.Tool.Name == "company_users_v1");
        Assert.Contains(listed, entry => entry.Tool.Name == "members_v1");
        Assert.DoesNotContain(listed, entry => entry.Tool.Name == "another_area_v1");
        Assert.DoesNotContain(listed, entry => entry.Tool.Name == "disabled_area_v1");

        permissions.Granted = Projection(includeCompany: false);
        var reloaded = await catalog.ListAsync(ct);
        Assert.Equal(2, permissions.Reads);
        Assert.DoesNotContain(reloaded, entry => entry.Tool.Name == "company_users_v1");

        var read = Assert.Single(listed, entry => entry.Tool.Name == "org_users_v1");
        source.BeforeReturn = () => permissions.Granted = new([], new Dictionary<Guid, IReadOnlyList<string>>(), []);
        var result = await read.Invoker!.InvokeAsync(read.Read!, JsonSerializer.SerializeToElement(new { }), ct);

        Assert.Equal(1, source.Reads);
        Assert.Equal(4, permissions.Reads);
        Assert.Equal(CapabilityErrors.NotAvailable, result.Error);

        var denied = await read.Invoker!.InvokeAsync(read.Read!, JsonSerializer.SerializeToElement(new { }), ct);

        Assert.Equal(1, source.Reads);
        Assert.Equal(5, permissions.Reads);
        Assert.Equal(CapabilityErrors.NotAvailable, denied.Error);
    }

    [Fact]
    public async Task An_action_is_listed_only_while_every_module_its_save_route_requires_is_on()
    {
        var caller = new IntegrationCapabilityCaller(new CurrentIntegration(), new CountingPermissions(Projection(includeCompany: false)),
            new Companies(), new Features("whatsapp"));
        var catalog = new McpCapabilityCatalog([], new ReportQueryPolicy([]), caller, new ReadOnly(new Source()), [new Actions()],
            [new Writer()], new Help());

        var listed = await catalog.ListAsync(TestContext.Current.CancellationToken);

        Assert.Contains(listed, entry => entry.Tool.Name == "numbers_edit_v1");
        Assert.DoesNotContain(listed, entry => entry.Tool.Name == "assistants_create_v1");
    }

    /// <summary>La ayuda solo se ofrece si hay un tema de organización publicado para credenciales.</summary>
    [Fact]
    public async Task Help_is_offered_only_while_there_is_an_article_for_an_organization()
    {
        Assert.Contains("org_help_v1", await ListAsync(new Help(true, Access.Platform, Access.Business)));
        Assert.DoesNotContain("org_help_v1", await ListAsync(new Help(false, Access.Business)));
        Assert.DoesNotContain("org_help_v1", await ListAsync(new Help(true, Access.Platform)));
        Assert.DoesNotContain("org_help_v1", await ListAsync(new Help()));

        static async Task<string[]> ListAsync(Help help)
        {
            var caller = new IntegrationCapabilityCaller(new CurrentIntegration(), new CountingPermissions(Projection(includeCompany: false)),
                new Companies(), new Features());
            var catalog = new McpCapabilityCatalog([], new ReportQueryPolicy([]), caller, new ReadOnly(new Source()), [], [], help);
            return [.. (await catalog.ListAsync(TestContext.Current.CancellationToken)).Select(entry => entry.Tool.Name)];
        }
    }

    private static BusinessPermissions Projection(bool includeCompany) => new(OrganizationGrant,
        includeCompany ? new Dictionary<Guid, IReadOnlyList<string>> { [Company] = ["company.users.read"] }
            : new Dictionary<Guid, IReadOnlyList<string>>(), OrganizationGrant)
    { TenantId = Tenant };

    private sealed class Source : IReadCapabilitySource
    {
        public System.Resources.ResourceManager Texts { get; } = new StubResourceManager();

        public IReadOnlyList<ReadCapability> Capabilities { get; } =
        [
            new("org_users", 1, Access.Business, OrganizationGrant, null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.users" },
            new("organization_audit", 1, Access.Business, OrganizationGrant, null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.audit" },
            new("company_users", 1, Access.Business, ["company.users.read"], null, [new("companyId", "uuid", true)]) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.companies.members" },
            new("another_area", 1, Access.Business, ["other.read"], null, []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
            new("disabled_area", 1, Access.Business, OrganizationGrant, "disabled", []) { Exposure = CapabilityExposure.Organization, Routes = [], Screen = null },
        ];

        internal Action? BeforeReturn { get; set; }
        internal int Reads { get; private set; }

        public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
            CancellationToken cancellationToken)
        {
            Reads++;
            BeforeReturn?.Invoke();
            return Task.FromResult(Result.Success<CapabilityData>(new Sample()));
        }
    }

    private sealed record Sample : CapabilityData;

    /// <summary>Una ayuda con un artículo por cada acceso pedido.</summary>
    private sealed class Help(bool published = false, params Access[] accesses) : IHelpArticleReader
    {
        public IReadOnlyList<HelpArticleMetadata> Catalog { get; } = [.. accesses.Select(access =>
            new HelpArticleMetadata(access.ToString(), access.ToString(), [access], null, null)
            {
                Titles = new Dictionary<string, string>(),
                ForIntegrations = published,
            })];

        public Task<IReadOnlyList<HelpArticleDocument>> SearchAsync(HelpArticleRequest request, HelpArticleContext context, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class Dataset : IReportDatasetSource
    {
        public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } =
        [
            new()
            {
                Key = "members", Version = 1, Access = Access.Business, Permissions = OrganizationGrant,
                Exposure = CapabilityExposure.Organization, Routes = [], Screen = "business.users",
                Dimensions = [], Metrics = [],
            },
        ];
    }

    private sealed class ReadOnly(Source source) : ICapabilityReadOnlyScope
    {
        public Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
            CancellationToken cancellationToken) where TService : notnull =>
            work((TService)(object)new IReadCapabilitySource[] { source }, cancellationToken);

        public bool IsStatementTimeout(Exception exception) => false;
    }

    private sealed class CurrentIntegration : ICurrentUser
    {
        public Guid? UserId => null;
        public Guid? IntegrationCredentialId => Credential;
        public Access? Access => Domain.Users.Access.Business;
    }

    private sealed class Features(params string[] modules) : IFeatureService
    {
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(key == "integrations" || modules.Contains(key));

        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Actions : IAssistantActionSaveSource
    {
        public IReadOnlyList<AssistantActionDefinition> Definitions { get; } =
        [
            Define("numbers.edit", []),
            Define("assistants.create", ["assistant"]),
        ];

        private static AssistantActionDefinition Define(string id, IReadOnlyList<string> alsoRequires) => new()
        {
            Id = id,
            Version = 1,
            Kind = AssistantActionKind.Create,
            Module = "whatsapp",
            AlsoRequires = alsoRequires,
            Requirement = AssistantActionRequirement.Organization(OrganizationGrant[0]),
            SaveRoute = Writer.Route,
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.whatsapp.assistants",
        };

        public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<AssistantActionSaveRequest>> ValidateAsync(AssistantActionResolution resolution, uint? expectedVersion,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Writer : IMcpActionWriter
    {
        internal const string Route = "POST api/organization/whatsapp/assistant/agents";

        public IReadOnlyList<string> SaveRoutes { get; } = [Route];

        public Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CountingPermissions(BusinessPermissions granted) : IPermissionService
    {
        internal BusinessPermissions Granted { get; set; } = granted;
        internal int Reads { get; private set; }

        public Task<BusinessPermissions> GetIntegrationPermissionsAsync(Guid credentialId, CancellationToken cancellationToken)
        {
            Assert.Equal(Credential, credentialId);
            Reads++;
            return Task.FromResult(Granted);
        }

        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Companies : ICompanyReader
    {
        public Task<IReadOnlyList<Application.Models.Tenancy.MemberDirectoryNameRow>> ListActiveChoicesAsync(
            IReadOnlySet<Guid>? permitted, int take, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> IsActiveAsync(Guid companyId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PagedResult<CompanyRow>> ListAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<CompanyRow?> FindByIdAsync(Guid companyId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<CompanyFilterCountsResponse> CountFiltersAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> ExistsTaxIdAsync(string country, string type, string number, Guid? excludedCompanyId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubResourceManager : System.Resources.ResourceManager
    {
        public override string GetString(string name, System.Globalization.CultureInfo? culture) => name;
    }
}
