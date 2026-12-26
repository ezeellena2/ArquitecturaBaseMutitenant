using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Qué ve cada permiso y qué abre cada formulario, sin base de datos. Las consultas de verdad las prueba <c>FormFolderMenuTests</c>.
/// </summary>
public sealed class FormFolderQueryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Menu_hides_empty_roots_for_non_managers_and_shows_them_for_managers()
    {
        var rootWithForm = Guid.NewGuid();
        var emptyRoot = Guid.NewGuid();
        var formId = Guid.NewGuid();
        var reader = new StubFolderReader(
            [
                new(rootWithForm, null, "Operaciones", FormIcon.Folder, null, 1),
                new(emptyRoot, null, "Vacía", "📊", null, 1),
            ],
            [new(rootWithForm, formId, "Parte diario", FormAudience.Employees, HasPendingApproval: false)]);

        var loader = CreateService(reader, [Permissions.Forms.RecordsCreate]);
        var loaderMenu = await loader.GetMenuAsync(Ct);
        Assert.True(loaderMenu.IsSuccess);
        Assert.False(loaderMenu.Value.CanManageFolders);
        Assert.Equal([rootWithForm], loaderMenu.Value.Folders.Select(folder => folder.Id));

        var manager = CreateService(reader, [Permissions.Forms.Manage, Permissions.Forms.Read]);
        var managerMenu = await manager.GetMenuAsync(Ct);
        Assert.True(managerMenu.IsSuccess);
        Assert.True(managerMenu.Value.CanManageFolders);
        Assert.Equal(2, managerMenu.Value.Folders.Count);
    }

    [Fact]
    public async Task Panel_computes_cm5_open_target_and_catalog_count_only_with_both_permissions()
    {
        var rootId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var empForm = Guid.NewGuid();
        var custForm = Guid.NewGuid();
        var reader = new StubFolderReader(
            [
                new(rootId, null, "Ventas", "💼", null, 2),
                new(subId, rootId, "Seguimiento", "📌", null, 1),
            ],
            [
                new(rootId, empForm, "Pedido interno", FormAudience.Employees, HasPendingApproval: true),
                new(subId, custForm, "Encuesta cliente", FormAudience.Customers, HasPendingApproval: false),
            ],
            catalogCount: 3);

        // Solo formrecords.create: ve Entry y canAddRecord=true; sin catalogCount.
        var entryOnly = CreateService(reader, [Permissions.Forms.RecordsCreate]);
        var entryPanel = await entryOnly.GetPanelAsync(rootId, Ct);
        Assert.True(entryPanel.IsSuccess);
        Assert.Null(entryPanel.Value.CatalogCount);
        Assert.Equal(FormFolderOpenTarget.Entry, Assert.Single(entryPanel.Value.Forms).OpenTarget);
        Assert.True(entryPanel.Value.Forms[0].CanAddRecord);

        // formrecords.read + formrecords.create: abre en Records con canAddRecord=true para Employees y false para Customers.
        var recordsAndCreate = CreateService(reader, [Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate]);
        var recordsPanel = await recordsAndCreate.GetPanelAsync(rootId, Ct);
        Assert.True(recordsPanel.IsSuccess);
        Assert.Equal(FormFolderOpenTarget.Records, recordsPanel.Value.Forms[0].OpenTarget);
        Assert.True(recordsPanel.Value.Forms[0].CanAddRecord);
        Assert.False(recordsPanel.Value.Subfolders[0].Forms[0].CanAddRecord);

        // Solo forms.read: abre en Design con canAddRecord=false.
        var designOnly = CreateService(reader, [Permissions.Forms.Read]);
        var designPanel = await designOnly.GetPanelAsync(rootId, Ct);
        Assert.True(designPanel.IsSuccess);
        Assert.Equal(FormFolderOpenTarget.Design, designPanel.Value.Forms[0].OpenTarget);
        Assert.False(designPanel.Value.Forms[0].CanAddRecord);

        // forms.manage + formcatalogs.read: recibe catalogCount.
        var managerWithCatalogs = CreateService(reader, [Permissions.Forms.Manage, Permissions.Forms.Read, Permissions.Forms.CatalogsRead]);
        var fullPanel = await managerWithCatalogs.GetPanelAsync(rootId, Ct);
        Assert.True(fullPanel.IsSuccess);
        Assert.Equal(3, fullPanel.Value.CatalogCount);
    }

    [Fact]
    public async Task A_full_panel_stays_under_its_cap_and_says_which_folders_were_cut()
    {
        var root = new FormFolderMetaRow(Guid.NewGuid(), null, "Operaciones", FormIcon.Folder, null, 1);
        FormFolderMetaRow[] folders = [root, .. Enumerable.Range(1, 49)
            .Select(index => new FormFolderMetaRow(Guid.NewGuid(), root.Id, $"Zona {index:D2}", FormIcon.Folder, null, 1))];
        // La última tiene tres: el recorte es de las que no entran, no de todas.
        FormFolderMenuFormRow[] forms = [.. folders.SelectMany((folder, position) => Enumerable.Range(1, position == 49 ? 3 : 100)
            .Select(index => new FormFolderMenuFormRow(folder.Id, Guid.NewGuid(), $"Formulario {index:D3}", FormAudience.Employees, false)))];

        var panel = await CreateService(new StubFolderReader(folders, forms), [Permissions.Forms.Manage]).GetPanelAsync(root.Id, Ct);

        Assert.True(panel.IsSuccess);
        (int Shown, int Total, bool HasMore)[] parts =
        [
            (panel.Value.Forms.Count, panel.Value.TotalFormCount, panel.Value.HasMoreForms),
            .. panel.Value.Subfolders.Select(folder => (folder.Forms.Count, folder.TotalFormCount, folder.HasMoreForms)),
        ];
        Assert.InRange(parts.Sum(part => part.Shown), 1, FormFolderLimits.MaxPanelForms);
        Assert.All(parts[..^1], part => Assert.Equal((40, 100, true), part));
        Assert.Equal((3, 3, false), parts[^1]);
    }

    [Fact]
    public async Task With_two_permissions_each_form_opens_where_that_person_can_work()
    {
        var rootId = Guid.NewGuid();
        var reader = new StubFolderReader([new(rootId, null, "Ventas", "💼", null, 1)],
        [
            new(rootId, Guid.NewGuid(), "Encuesta", FormAudience.Customers, HasPendingApproval: true),
            new(rootId, Guid.NewGuid(), "Pedido", FormAudience.Employees, HasPendingApproval: true),
            new(rootId, Guid.NewGuid(), "Visita", FormAudience.Both, HasPendingApproval: false),
        ]);

        // Lo que espera una decisión va primero, y cargar sigue a un toque si es para empleados.
        Assert.Equal([(FormFolderOpenTarget.Approvals, false), (FormFolderOpenTarget.Approvals, true), (FormFolderOpenTarget.Entry, true)],
            await OpensAsync(Permissions.Forms.ApprovalsDecide, Permissions.Forms.RecordsCreate));
        Assert.Equal([(FormFolderOpenTarget.Approvals, false), (FormFolderOpenTarget.Approvals, false), (FormFolderOpenTarget.Design, false)],
            await OpensAsync(Permissions.Forms.ApprovalsDecide, Permissions.Forms.Read));
        Assert.Equal([(FormFolderOpenTarget.Records, false), (FormFolderOpenTarget.Records, true), (FormFolderOpenTarget.Records, true)],
            await OpensAsync(Permissions.Forms.ApprovalsDecide, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate));

        async Task<(FormFolderOpenTarget, bool)[]> OpensAsync(params string[] granted) =>
            [.. (await CreateService(reader, granted).GetPanelAsync(rootId, Ct)).Value.Forms.Select(form => (form.OpenTarget, form.CanAddRecord))];
    }

    [Fact]
    public async Task An_integration_credential_adds_no_own_records_nor_approvals()
    {
        var reader = new StubFolderReader([], []);
        string[] granted = [Permissions.Forms.RecordsCreate, Permissions.Forms.ApprovalsDecide];

        Assert.True((await CreateService(reader, granted).ListOptionsAsync(new ListFormFolderOptionsRequest(), Ct)).IsSuccess);
        var person = reader.LastVisibility!.FormVisibility!;
        Assert.NotNull(person.MemberUserId);
        Assert.Equal(person.MemberUserId, person.ApprovalViewer?.UserId);

        var credential = CreateService(reader, granted, integrationCredentialId: Guid.NewGuid());
        Assert.True((await credential.ListOptionsAsync(new ListFormFolderOptionsRequest(), Ct)).IsSuccess);
        var integration = reader.LastVisibility!.FormVisibility!;
        Assert.True(integration.CanCreateRecords);
        Assert.Null(integration.MemberUserId);
        Assert.Null(integration.ApprovalViewer);
    }

    [Fact]
    public async Task Search_says_every_folder_of_a_form_and_where_it_opens_for_who_sees_forms()
    {
        var (rootId, subId, formId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var reader = new StubFolderReader(
            [new(rootId, null, "Ventas", "💼", null, 1), new(subId, rootId, "Seguimiento", "📌", null, 1)],
            [
                new(rootId, formId, "Pedido", FormAudience.Employees, HasPendingApproval: false),
                new(subId, formId, "Pedido", FormAudience.Employees, HasPendingApproval: false),
            ]);
        var request = new SearchFormFolderMenuFormsRequest { Search = "pedido" };

        var found = await CreateService(reader, [Permissions.Forms.RecordsCreate]).SearchMenuFormsAsync(request, Ct);
        Assert.True(found.IsSuccess);
        Assert.Equal(
            [
                new FormFolderFormPlace(formId, "Pedido", rootId, "Ventas", null, null, FormFolderOpenTarget.Entry, CanAddRecord: true),
                new FormFolderFormPlace(formId, "Pedido", subId, "Seguimiento", rootId, "Ventas", FormFolderOpenTarget.Entry, CanAddRecord: true),
            ], found.Value.Items);

        var catalogsOnly = await CreateService(reader, [Permissions.Forms.CatalogsManage]).SearchMenuFormsAsync(request, Ct);
        Assert.Equal(ErrorType.Forbidden, catalogsOnly.Error.Type);
    }

    [Fact]
    public async Task Ids_and_folder_filters_reject_empty_ones_and_more_than_a_hundred()
    {
        Guid[] ids = [.. Enumerable.Range(0, FormFolderLimits.MaxOptionIds + 1).Select(_ => Guid.NewGuid())];
        Assert.Empty(await OptionErrorsAsync(ids[1..]));
        Assert.Equal(["ids"], await OptionErrorsAsync(ids));
        Assert.Equal(["ids.1"], await OptionErrorsAsync([ids[0], Guid.Empty]));
        // Una lista larga de vacíos da un error y no ciento uno.
        Assert.Equal(["ids"], await OptionErrorsAsync(new Guid[FormFolderLimits.MaxOptionIds + 1]));

        var emptyFolder = await RequestValidator.ValidateAsync(new SearchFormFolderMenuFormsRequest { FolderId = Guid.Empty },
            [new SearchFormFolderMenuFormsRequestValidator()], Ct);
        Assert.Equal(["folderId"], emptyFolder?.Errors.Keys);

        static async Task<IEnumerable<string>> OptionErrorsAsync(Guid[] asked) =>
            (await RequestValidator.ValidateAsync(new ListFormFolderOptionsRequest { Ids = asked },
                [new ListFormFolderOptionsRequestValidator()], Ct))?.Errors.Keys ?? [];
    }

    [Fact]
    public async Task Options_grants_all_destinations_to_catalogs_manage_and_restricts_roots_only_to_forms_manage()
    {
        var reader = new StubFolderReader([], []);

        var catalogsManager = CreateService(reader, [Permissions.Forms.CatalogsManage, Permissions.Forms.CatalogsRead]);
        var ok = await catalogsManager.ListOptionsAsync(new ListFormFolderOptionsRequest { Scope = "catalogs" }, Ct);
        Assert.True(ok.IsSuccess);
        Assert.Equal(FormFolderOptionVisibilityMode.All, reader.LastVisibility?.Mode);

        var rootsForbidden = await catalogsManager.ListOptionsAsync(new ListFormFolderOptionsRequest { RootsOnly = true }, Ct);
        Assert.True(rootsForbidden.IsFailure);
        Assert.Equal(ErrorType.Forbidden, rootsForbidden.Error.Type);

        var catalogsReader = CreateService(reader, [Permissions.Forms.CatalogsRead]);
        var readerOk = await catalogsReader.ListOptionsAsync(new ListFormFolderOptionsRequest { Scope = "catalogs" }, Ct);
        Assert.True(readerOk.IsSuccess);
        Assert.Equal(FormFolderOptionVisibilityMode.WithCatalogsOnly, reader.LastVisibility?.Mode);

        var mcpCredential = CreateService(reader, [Permissions.Forms.CatalogsManage], integrationCredentialId: Guid.NewGuid());
        var mcpOk = await mcpCredential.ListOptionsAsync(new ListFormFolderOptionsRequest(), Ct);
        Assert.True(mcpOk.IsSuccess);
        Assert.Equal(FormFolderOptionVisibilityMode.All, reader.LastVisibility?.Mode);

        var noPerms = CreateService(reader, []);
        var denied = await noPerms.ListOptionsAsync(new ListFormFolderOptionsRequest(), Ct);
        Assert.True(denied.IsFailure);
        Assert.Equal(ErrorType.Forbidden, denied.Error.Type);
    }

    private static FormFolderQueryService CreateService(StubFolderReader reader, IReadOnlyList<string> granted,
        Guid? integrationCredentialId = null)
    {
        var permissions = new StubPermissionService(granted);
        var user = new StubCurrentUser(integrationCredentialId is null ? Guid.NewGuid() : null, integrationCredentialId);
        var roleId = Guid.NewGuid();
        var roles = InterfaceStub.Of<IRoleReader>(new()
        {
            [nameof(IRoleReader.ListOrganizationRoleIdsAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>>([roleId]),
            [nameof(IRoleReader.ListPermissionsByRoleAsync)] = _ => Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(
                new Dictionary<Guid, IReadOnlyList<string>> { [roleId] = granted }),
        });
        return new FormFolderQueryService(
            reader, user, permissions, new FormApprovalAccessGuard(new FormActionRoleGuard(roles, null!, null!, null!, null!, null!), permissions),
            new StubValidator(), TimeProvider.System, NullLogger<FormFolderQueryService>.Instance);
    }

    private sealed class StubCurrentUser(Guid? userId, Guid? integrationCredentialId) : ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Business;
        public Guid? IntegrationCredentialId => integrationCredentialId;
    }

    private sealed class StubPermissionService(IReadOnlyList<string> granted) : IPermissionService
    {
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken ct) => Task.FromResult(granted);
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken ct) => Task.FromResult(granted);
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(new Dictionary<Guid, IReadOnlyList<string>>());
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult(new BusinessPermissions(granted, new Dictionary<Guid, IReadOnlyList<string>>(), granted));
        public Task<BusinessPermissions> GetIntegrationPermissionsAsync(Guid credentialId, CancellationToken ct) =>
            Task.FromResult(new BusinessPermissions(granted, new Dictionary<Guid, IReadOnlyList<string>>(), granted) { TenantId = Guid.NewGuid() });
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct) =>
            Task.FromResult(granted.Contains(permission, StringComparer.Ordinal));
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions p, Guid companyId, string permission, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? orgPermission, CancellationToken ct) => Task.FromResult(false);
    }

    private sealed class StubValidator : IRequestValidator
    {
        public Task<ValidationError?> ValidateAsync<TRequest>(TRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<ValidationError?>(null);
    }

    private sealed class StubFolderReader(
        IReadOnlyList<FormFolderMetaRow> metas,
        IReadOnlyList<FormFolderMenuFormRow> menuForms,
        int catalogCount = 0) : IFormFolderReader
    {
        public FormFolderOptionVisibility? LastVisibility { get; private set; }

        public Task<bool> ExistsAsync(Guid folderId, CancellationToken ct) => Task.FromResult(metas.Any(m => m.Id == folderId));
        public Task<IReadOnlyList<FormFolderMetaRow>> ListAllMetaAsync(CancellationToken ct) => Task.FromResult(metas);
        public Task<IReadOnlyList<Guid>> ListFolderIdsWithVisibleFormsAsync(FormFolderMenuVisibility visibility, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. Visible(visibility).Select(row => row.FolderId).Distinct()]);
        public Task<IReadOnlyDictionary<Guid, int>> ListVisibleFormCountsAsync(
            FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, int>>(Visible(visibility).Where(row => folderIds.Contains(row.FolderId))
                .GroupBy(row => row.FolderId).ToDictionary(folder => folder.Key, folder => folder.Count()));
        public Task<IReadOnlyList<FormFolderMenuFormRow>> ListVisibleMenuFormsAsync(
            FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, int perFolder, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormFolderMenuFormRow>>([.. Visible(visibility).Where(row => folderIds.Contains(row.FolderId))
                .GroupBy(row => row.FolderId).SelectMany(folder => folder.Take(perFolder))]);
        public Task<PagedResult<FormFolderPlacedFormRow>> SearchVisibleMenuFormsAsync(
            SearchFormFolderMenuFormsRequest request, FormFolderMenuVisibility visibility, CancellationToken ct) =>
            Task.FromResult(PagedResult.Slice([.. Visible(visibility).Select(row => Place(row, metas.Single(meta => meta.Id == row.FolderId)))], request));
        public Task<int> CountCatalogsInFoldersAsync(IReadOnlyCollection<Guid> folderIds, CancellationToken ct) => Task.FromResult(catalogCount);
        public Task<FormFolderCountsRow?> FindDetailCountsAsync(Guid folderId, CancellationToken ct) =>
            Task.FromResult<FormFolderCountsRow?>(new FormFolderCountsRow(0, 0, catalogCount, 0, catalogCount));
        public Task<PagedResult<FormFolderOptionRow>> ListOptionsAsync(
            ListFormFolderOptionsRequest request, FormFolderOptionVisibility visibility, CancellationToken ct)
        {
            LastVisibility = visibility;
            return Task.FromResult(PagedResult.Empty<FormFolderOptionRow>(request));
        }
        public Task<PagedResult<FormFolderFormOptionRow>> ListAssignableFormsAsync(ListFormFolderFormsRequest request, CancellationToken ct) =>
            Task.FromResult(PagedResult.Empty<FormFolderFormOptionRow>(request));
        public Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListFormBadgesAsync(IReadOnlyCollection<Guid> formIds, int perElement, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FormFolderBadgesRow>>(new Dictionary<Guid, FormFolderBadgesRow>());
        public Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListCatalogBadgesAsync(IReadOnlyCollection<Guid> catalogIds, int perElement, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FormFolderBadgesRow>>(new Dictionary<Guid, FormFolderBadgesRow>());
        public Task<IReadOnlyDictionary<Guid, uint>> ListFormFolderVersionsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, uint>> ListCatalogFolderVersionsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>?> ListFolderIdsForFormAsync(Guid formId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>?>([]);
        public Task<IReadOnlyList<Guid>?> ListFolderIdsForCatalogAsync(Guid catalogId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>?>([]);
        public Task<FormFolderMetaRow?> FindBySystemKeyAsync(string systemKey, CancellationToken ct) => Task.FromResult<FormFolderMetaRow?>(null);

        private IEnumerable<FormFolderMenuFormRow> Visible(FormFolderMenuVisibility visibility) => menuForms
            .Where(row => visibility.CanManageFolders || visibility.CanReadForms || visibility.CanReadRecords
                || (visibility.CanCreateRecords && row.Audience is FormAudience.Employees or FormAudience.Both)
                || (visibility.CanDecideApprovals && row.HasPendingApproval));

        private FormFolderPlacedFormRow Place(FormFolderMenuFormRow row, FormFolderMetaRow folder) =>
            new(row.FormId, row.Name, row.Audience, row.HasPendingApproval, folder.Id, folder.Name, folder.ParentFolderId,
                metas.SingleOrDefault(meta => meta.Id == folder.ParentFolderId)?.Name);
    }
}
