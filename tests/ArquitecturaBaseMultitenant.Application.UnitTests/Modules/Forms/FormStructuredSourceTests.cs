using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormStructuredSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public void The_availability_policy_offers_only_a_form_with_an_active_version_and_without_deactivation()
    {
        var nowUtc = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
        var userId = Guid.NewGuid();
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Nombre", Help: null, Required: false, 80, null, null, null,
                CatalogId: null, Presentation: null, [])], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        Assert.False(FormAvailabilityPolicy.IsAvailable(state));

        var version = FormVersion.Seal(definition, 1, userId, nowUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, userId, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
        Assert.True(FormAvailabilityPolicy.IsAvailable(state));

        Assert.True(state.Deactivate(userId, nowUtc.AddHours(1)).IsSuccess);
        Assert.False(FormAvailabilityPolicy.IsAvailable(state));
        Assert.False(FormAvailabilityPolicy.IsAvailable(null, nowUtc));
        Assert.False(FormAvailabilityPolicy.IsAvailable(null, null));
    }

    [Fact]
    public async Task Filters_by_feature_audience_and_member_permission_and_returns_counts_without_option_names()
    {
        var offerHarness = new FormOfferBuilderTests.OfferTestHarness();
        var catalogId = Guid.NewGuid();
        offerHarness.AddManualCatalog(catalogId, "Productos", totalActive: 3);

        var fieldId = Guid.NewGuid();
        var questionsJson = JsonSerializer.Serialize<IReadOnlyList<FormDraftQuestion>>(
        [
            new FormDraftQuestion(fieldId, FormQuestionType.Choice, "Producto", null, true, null, null, null, null, catalogId, null, []),
        ], JsonOptions);

        var employeesRow = new FormStoredPublishedVersionRow(
            Guid.NewGuid(), Guid.NewGuid(), 1, "EMP", "Parte interno", FormAudience.Employees, "Enviar", questionsJson, null, new string('a', 64));
        var customersRow = new FormStoredPublishedVersionRow(
            Guid.NewGuid(), Guid.NewGuid(), 2, "CLI", "Reclamo de cliente", FormAudience.Customers, "Enviar", questionsJson, null, new string('b', 64));
        var bothRow = new FormStoredPublishedVersionRow(
            Guid.NewGuid(), Guid.NewGuid(), 1, "AMB", "Encuesta general", FormAudience.Both, "Enviar", questionsJson, null, new string('c', 64));

        var reader = new FakeFormReader(employeesRow, customersRow, bothRow);
        var features = new FakeFeatureService { Enabled = false };
        var permissions = new FakePermissions();
        var users = new FakeUsers();
        var cultures = new FakeCultures();
        var source = new FormStructuredSource(features, reader, offerHarness.Builder, permissions, users, cultures);

        var memberId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var page = new ListFormsRequest();
        users.ActiveUserIds.Add(memberId);

        // Con forms apagada -> no disponible y listas vacías.
        Assert.False(await source.IsAvailableAsync(Ct));
        Assert.Empty((await source.ListSendableAsync(StructuredRecipient.Contact(contactId), page, Ct)).Items);

        features.Enabled = true;
        Assert.True(await source.IsAvailableAsync(Ct));

        // Un empleado sin formrecords.create no recibe formularios.
        Assert.Empty((await source.ListSendableAsync(StructuredRecipient.Member(memberId), page, Ct)).Items);
        Assert.Null(await source.FindSendableAsync(StructuredRecipient.Member(memberId), employeesRow.DefinitionId, employeesRow.VersionId, Ct));

        // Con formrecords.create ve Employees y Both, nunca Customers; solo llegan conteos y nunca nombres de opciones.
        permissions.AllowedUsers.Add(memberId);
        var memberList = await source.ListSendableAsync(StructuredRecipient.Member(memberId), page, Ct);
        Assert.Equal(["Encuesta general", "Parte interno"], memberList.Items.Select(item => item.Name));
        var count = Assert.Single(memberList.Items[0].OptionCounts);
        Assert.Equal(fieldId, count.FieldId);
        Assert.Equal(3, count.Count);

        // Un cliente ve Customers y Both, nunca Employees.
        var customerList = await source.ListSendableAsync(StructuredRecipient.Contact(contactId), page, Ct);
        Assert.Equal(["Encuesta general", "Reclamo de cliente"], customerList.Items.Select(item => item.Name));

        var sendable = await source.FindSendableAsync(StructuredRecipient.Contact(contactId), customersRow.DefinitionId, customersRow.VersionId, Ct);
        Assert.NotNull(sendable);
        Assert.Equal(3, sendable!.Offers[fieldId].Count);
        Assert.Null(await source.FindSendableAsync(StructuredRecipient.Contact(contactId), employeesRow.DefinitionId, employeesRow.VersionId, Ct));
    }

    [Fact]
    public async Task A_page_of_forms_reads_each_shared_catalog_once_per_limit_and_keeps_each_form_own_counts()
    {
        var offerHarness = new FormOfferBuilderTests.OfferTestHarness();
        var productsId = Guid.NewGuid();
        var techniciansId = Guid.NewGuid();
        offerHarness.AddManualCatalog(productsId, "Productos", totalActive: 3);
        offerHarness.AddMembersCatalog(techniciansId, "Técnicos", new Domain.Forms.FormCatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: true, MembersCatalogSource.Company, null, null));
        offerHarness.Members.Add(new MemberDirectoryRow(Guid.NewGuid(), "Laura Ríos", ["Norte"]));
        offerHarness.Members.Add(new MemberDirectoryRow(Guid.NewGuid(), "Pablo Díaz", ["Sur"]));

        // Tres formularios eligen uno de «Productos» y uno de «Técnicos»; el último pide además entre 4 y 5 productos.
        var rows = new List<FormStoredPublishedVersionRow>();
        for (var i = 1; i <= 3; i++)
        {
            List<FormDraftQuestion> questions =
            [
                new(Guid.NewGuid(), FormQuestionType.Choice, "Producto", null, true, null, null, null, null, productsId, null, []),
                new(Guid.NewGuid(), FormQuestionType.Choice, "Técnico", null, true, null, null, null, null, techniciansId, null, []),
            ];
            if (i == 3)
            {
                questions.Add(new(Guid.NewGuid(), FormQuestionType.MultiChoice, "Repuestos", null, true, null, null, 4, 5, productsId, null, []));
            }

            rows.Add(new FormStoredPublishedVersionRow(Guid.NewGuid(), Guid.NewGuid(), 1, $"F{i}", $"Formulario {i}", FormAudience.Both,
                "Enviar", JsonSerializer.Serialize<IReadOnlyList<FormDraftQuestion>>(questions, JsonOptions), null, new string('a', 64)));
        }

        var memberId = Guid.NewGuid();
        var users = new FakeUsers();
        users.ActiveUserIds.Add(memberId);
        var permissions = new FakePermissions();
        permissions.AllowedUsers.Add(memberId);
        var source = new FormStructuredSource(new FakeFeatureService { Enabled = true }, new FakeFormReader([.. rows]),
            offerHarness.Builder, permissions, users, new FakeCultures());

        var list = await source.ListSendableAsync(StructuredRecipient.Member(memberId), new ListFormsRequest(), Ct);

        // Una sola lectura de «Productos» por tope (201 al elegir una, 21 al elegir varias), no una por formulario y pregunta.
        Assert.Equal([(productsId, 201), (productsId, 21)], offerHarness.CatalogReader.BatchTakes);
        Assert.Equal(["Formulario 1", "Formulario 2", "Formulario 3"], list.Items.Select(item => item.Name));
        foreach (var item in list.Items)
        {
            Assert.Equal([3, 2], item.OptionCounts.Take(2).Select(count => count.Count));
        }

        Assert.Empty(list.Items[0].OfferProblems);
        var tooFew = Assert.Single(list.Items[2].OfferProblems);
        Assert.Equal(FormOfferErrors.TooFewOptionsCode, tooFew.Code);
        Assert.Equal(4, tooFew.MinSelections);
    }

    private sealed class FakeFeatureService : IFeatureService
    {
        public bool Enabled { get; set; }
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) => Task.FromResult(Enabled && key == "forms");
        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(Enabled ? ["forms"] : []);
    }

    private sealed class FakeFormReader(params FormStoredPublishedVersionRow[] rows) : IFormReader
    {
        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(
            IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct)
        {
            var matches = rows.Where(row => audiences.Contains(row.Audience))
                .OrderBy(row => row.Name, StringComparer.Ordinal)
                .ToArray();
            return Task.FromResult(PagedResult.Slice(matches, page));
        }

        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(
            Guid formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) =>
            Task.FromResult(rows.FirstOrDefault(row =>
                row.DefinitionId == formId && row.VersionId == versionId && audiences.Contains(row.Audience)));

        public Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId, IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByFiltersAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakePermissions : IPermissionService
    {
        public HashSet<Guid> AllowedUsers { get; } = [];
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(permission == Permissions.Forms.RecordsCreate && AllowedUsers.Contains(userId));
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeUsers : IUserStatusReader
    {
        public HashSet<Guid> ActiveUserIds { get; } = [];
        public Task<UserStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<UserStatus?>(ActiveUserIds.Contains(userId) ? UserStatus.Active : UserStatus.Suspended);
        public Task<IReadOnlyCollection<Guid>> ListActiveAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Guid>>([.. userIds.Where(ActiveUserIds.Contains)]);
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> ListDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCultures : IAccountCultureReader
    {
        public Task<string?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>("es-AR");
        public Task<string?> FindByVerifiedPhoneAsync(string phoneNumber, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
