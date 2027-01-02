using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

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
        var source = CreateSource(features, reader, offerHarness.Builder, permissions, users, cultures);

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

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_enabled_recipient_reads_carry_the_icon_outside_the_form_and_document_models(bool? enabled)
    {
        var field = Guid.NewGuid();
        var questions = JsonSerializer.Serialize<IReadOnlyList<FormDraftQuestion>>(
            [new(field, FormQuestionType.ShortText, "Artículo", null, true, 80, null, null, null, null, null, [])], JsonOptions);
        var row = new FormStoredPublishedVersionRow(Guid.NewGuid(), Guid.NewGuid(), 1, "PED", "Pedidos",
            FormAudience.Customers, "Enviar", questions, null, new string('a', 64))
        { Icon = "🚚", OfferWhen = "Pedido" };
        var hidden = row with { DefinitionId = Guid.NewGuid(), VersionId = Guid.NewGuid(), Audience = FormAudience.Employees };
        var reader = new FakeFormReader(row, hidden)
        {
            Reading = new FormReading("Pedido", false, [new(field, "Artículo", [], null)], [field], null),
        };
        var features = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = _ => Task.FromResult(true),
        });
        var users = new FakeUsers();
        var resend = new FormStructuredResendPolicy(new FakeTenantContext { TenantId = Guid.NewGuid() }, features, users,
            InterfaceStub.Of<IRoleReader>([]));
        var offers = new FormOfferBuilderTests.OfferTestHarness().Builder;
        var registrations = new ServiceCollection();
        if (enabled is { } value) registrations.AddSingleton(new FormIconAvailability(EditingEnabled: true, InWhatsApp: value));
        using var services = registrations.BuildServiceProvider();
        var source = ActivatorUtilities.CreateInstance<FormStructuredSource>(services, new FakeFeatureService { Enabled = true },
            reader, offers, new FakePermissions(), users, new FakeCultures(), resend);
        var documents = ActivatorUtilities.CreateInstance<FormDocumentCandidateBuilder>(services, reader, resend, offers);
        var customer = StructuredRecipient.Contact(Guid.NewGuid());

        Assert.Null(await source.FindSendableAsync(customer, hidden.DefinitionId, hidden.VersionId, Ct));
        Assert.Null(await documents.FindAsync(hidden.DefinitionId, customer, Ct));
        var form = await source.FindSendableByVersionAsync(customer, row.VersionId, Ct);
        var candidate = Assert.Single(await documents.BuildAsync(customer, Ct));
        Assert.NotNull(form);
        Assert.Equal(row.Name, form.Version.Name);
        Assert.Equal(row.Name, candidate.Model.Name);
        var match = Assert.Single(await source.ListOfferCandidatesAsync(customer, Ct));
        Assert.Equal(row.Name, match.Name);
        var encodedIcon = JsonSerializer.Serialize(row.Icon, JsonOptions);
        Assert.DoesNotContain(encodedIcon, JsonSerializer.Serialize(match, JsonOptions));
        Assert.DoesNotContain(encodedIcon, JsonSerializer.Serialize(candidate.Model, JsonOptions));
        var expected = enabled == true ? row.Icon : null;
        Assert.Equal((expected, expected), (form.Icon, candidate.Icon));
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
        var source = CreateSource(new FakeFeatureService { Enabled = true }, new FakeFormReader([.. rows]),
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

    [Fact]
    public async Task The_replaced_the_failed_and_every_version_of_a_deactivated_or_deleted_form_are_retired_but_never_the_active_one()
    {
        var deactivatedAtUtc = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
        Guid active = Guid.NewGuid(), replaced = Guid.NewGuid(), failed = Guid.NewGuid(), neverActivated = Guid.NewGuid();
        Guid deactivated = Guid.NewGuid(), deactivatedOld = Guid.NewGuid(), deleted = Guid.NewGuid(), foreign = Guid.NewGuid();
        var reader = new FakeFormReader();
        reader.Usages.AddRange(
        [
            // En uso: la activa de un formulario activo; la anterior, reemplazada, y la de una publicación que no salió.
            new FormVersionUsageRow(active, active, null, IsDeleted: false, HasOpenPublication: false),
            new FormVersionUsageRow(replaced, active, null, IsDeleted: false, HasOpenPublication: false),
            new FormVersionUsageRow(failed, active, null, IsDeleted: false, HasOpenPublication: false),
            // La primera publicación de un formulario no salió: quedó sin versión activa.
            new FormVersionUsageRow(neverActivated, null, null, IsDeleted: false, HasOpenPublication: false),
            // Dado de baja: todas, también la que sigue siendo su versión activa.
            new FormVersionUsageRow(deactivated, deactivated, deactivatedAtUtc, IsDeleted: false, HasOpenPublication: false),
            new FormVersionUsageRow(deactivatedOld, deactivated, deactivatedAtUtc, IsDeleted: false, HasOpenPublication: false),
            // Borrado: todas, aunque la fila de estado conserve su versión activa.
            new FormVersionUsageRow(deleted, deleted, null, IsDeleted: true, HasOpenPublication: false),
        ]);
        var source = CreateSource(new FakeFeatureService { Enabled = true }, reader, new FormOfferBuilderTests.OfferTestHarness().Builder,
            new FakePermissions(), new FakeUsers(), new FakeCultures());

        var retired = await source.FilterRetiredAsync(
            [active, replaced, failed, neverActivated, deactivated, deactivatedOld, deleted, foreign, replaced], Ct);

        Assert.Equal(new[] { replaced, failed, neverActivated, deactivated, deactivatedOld, deleted }.Order(), retired.Order());
        Assert.Equal(1, reader.UsageReads);
        Assert.Empty(await source.FilterRetiredAsync([], Ct));
        Assert.Equal(1, reader.UsageReads);
    }

    [Fact]
    public async Task An_open_publication_suspends_the_answer_for_every_version_of_its_form()
    {
        var deactivatedAtUtc = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
        Guid active = Guid.NewGuid(), replaced = Guid.NewGuid(), publishing = Guid.NewGuid();
        Guid deactivated = Guid.NewGuid(), reactivating = Guid.NewGuid(), otherReplaced = Guid.NewGuid();
        var reader = new FakeFormReader();
        reader.Usages.AddRange(
        [
            // Publicando la versión 3: si falla, la 2 sigue en uso, y si sale, la 2 pasa a reemplazada en la próxima vuelta.
            new FormVersionUsageRow(active, active, null, IsDeleted: false, HasOpenPublication: true),
            new FormVersionUsageRow(replaced, active, null, IsDeleted: false, HasOpenPublication: true),
            new FormVersionUsageRow(publishing, active, null, IsDeleted: false, HasOpenPublication: true),
            // Reactivando uno dado de baja.
            new FormVersionUsageRow(deactivated, deactivated, deactivatedAtUtc, IsDeleted: false, HasOpenPublication: true),
            new FormVersionUsageRow(reactivating, deactivated, deactivatedAtUtc, IsDeleted: false, HasOpenPublication: true),
            // Otro formulario, sin publicación abierta, no se suspende.
            new FormVersionUsageRow(otherReplaced, Guid.NewGuid(), null, IsDeleted: false, HasOpenPublication: false),
        ]);
        var source = CreateSource(new FakeFeatureService { Enabled = true }, reader, new FormOfferBuilderTests.OfferTestHarness().Builder,
            new FakePermissions(), new FakeUsers(), new FakeCultures());

        var retired = await source.FilterRetiredAsync([active, replaced, publishing, deactivated, reactivating, otherReplaced], Ct);

        Assert.Equal([otherReplaced], retired);
    }

    private sealed class FakeFeatureService : IFeatureService
    {
        public bool Enabled { get; set; }
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) => Task.FromResult(Enabled && key == "forms");
        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(Enabled ? ["forms"] : []);
    }

    [Fact]
    public async Task Resend_checks_module_audience_and_recipient_permission_in_the_technical_tenant_scope()
    {
        var tenant = new FakeTenantContext { TenantId = Guid.NewGuid() };
        var roleId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var users = new FakeUsers();
        users.ActiveUserIds.Add(memberId);
        var enabled = true;
        var granted = false;
        var availability = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = args =>
                Task.FromResult(enabled && Equals(args[0], tenant.RequiredTenantId) && Equals(args[1], "forms")),
        });
        var roles = InterfaceStub.Of<IRoleReader>(new()
        {
            [nameof(IRoleReader.ListOrganizationRoleIdsAsync)] = args =>
                Task.FromResult<IReadOnlyList<Guid>>(Equals(args[0], memberId) ? [roleId] : []),
            [nameof(IRoleReader.ListPermissionsByRoleAsync)] = _ =>
                Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(new Dictionary<Guid, IReadOnlyList<string>>
                {
                    [roleId] = granted ? [Permissions.Forms.RecordsCreate] : [],
                }),
        });
        var version = new FormStoredPublishedVersionRow(Guid.NewGuid(), Guid.NewGuid(), 1, "EMP", "Parte interno",
            FormAudience.Employees, "Enviar", "[]", null, new string('a', 64));
        var source = new FormStructuredSource(new FakeFeatureService { Enabled = false }, new FakeFormReader(version),
            new FormOfferBuilderTests.OfferTestHarness().Builder, new FakePermissions(), users, new FakeCultures(),
            new FormStructuredResendPolicy(tenant, availability, users, roles));
        var recipient = StructuredRecipient.Member(memberId);

        Assert.Null(await source.FindSendableByVersionAsync(recipient, version.VersionId, Ct));
        granted = true;
        Assert.Equal(version.VersionId, (await source.FindSendableByVersionAsync(recipient, version.VersionId, Ct))?.Version.VersionId);
        Assert.Null(await source.FindSendableByVersionAsync(StructuredRecipient.Contact(Guid.NewGuid()), version.VersionId, Ct));
        Assert.Null(await source.FindSendableByVersionAsync(recipient, Guid.NewGuid(), Ct));
        enabled = false;
        Assert.Null(await source.FindSendableByVersionAsync(recipient, version.VersionId, Ct));
    }

    private static FormStructuredSource CreateSource(IFeatureService features, IFormReader reader, FormOfferBuilder offers,
        IPermissionService permissions, IUserStatusReader users, IAccountCultureReader cultures)
    {
        var tenant = new FakeTenantContext();
        var availability = InterfaceStub.Of<IPlatformTenantFeatureAvailability>([]);
        var roles = InterfaceStub.Of<IRoleReader>([]);
        return new FormStructuredSource(features, reader, offers, permissions, users, cultures,
            new FormStructuredResendPolicy(tenant, availability, users, roles));
    }

    [Fact]
    public async Task The_offer_list_backfills_after_catalog_problems_and_preview_resolves_no_person()
    {
        var tenant = new FakeTenantContext { TenantId = Guid.NewGuid() };
        var availability = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = _ => Task.FromResult(true),
        });
        var brokenCatalog = Guid.NewGuid();
        var brokenQuestions = JsonSerializer.Serialize<IReadOnlyList<FormDraftQuestion>>(
        [
            new(Guid.NewGuid(), FormQuestionType.Choice, "Catálogo inactivo", null, true, null, null, null, null, brokenCatalog, null, []),
        ], JsonOptions);

        static FormStoredPublishedVersionRow Row(string name, FormAudience audience, string questions) =>
            new(Guid.NewGuid(), Guid.NewGuid(), 1, "FRM", name, audience, "Enviar", questions, null, new string('a', 64))
            { OfferWhen = "Si coincide con la consulta" };

        var eligible = Row("B Cliente", FormAudience.Customers, "[]");
        var employee = Row("B Interno", FormAudience.Employees, "[]");
        var reader = new FakeFormReader([
            .. Enumerable.Range(0, 100).Select(index => Row($"A {index:D3}", FormAudience.Customers, brokenQuestions)),
            eligible, employee,
            Row("Aplicación", FormAudience.Customers, "[]") with { AppOnly = true },
            Row("Retirado", FormAudience.Customers, "[]") with { DeactivatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
        ]);
        var source = new FormStructuredSource(new FakeFeatureService(), reader, new FormOfferBuilderTests.OfferTestHarness().Builder,
            new FakePermissions(), new FakeUsers(), new FakeCultures(),
            new FormStructuredResendPolicy(tenant, availability, new FakeUsers(), InterfaceStub.Of<IRoleReader>([])));

        var real = Assert.Single(await source.ListOfferCandidatesAsync(StructuredRecipient.Contact(Guid.NewGuid()), Ct));
        Assert.Equal(eligible.DefinitionId, real.DefinitionId);
        Assert.Equal(eligible.OfferWhen, real.OfferWhen);
        var preview = Assert.Single(await source.ListPreviewOfferCandidatesAsync(StructuredConversationInbox.Internal, Ct));
        Assert.Equal(employee.DefinitionId, preview.DefinitionId);
    }

    private sealed class FakeFormReader(params FormStoredPublishedVersionRow[] rows) : IFormReader
    {
        public Task<IReadOnlyList<FormStoredPublishedVersionRow>> ListOfferCandidateVersionsAsync(
            IReadOnlyCollection<FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormStoredPublishedVersionRow>>(
                [.. rows.Where(row => audiences.Contains(row.Audience) && !row.AppOnly && !row.PublishedWithoutNumber && row.OfferWhen is not null
                        && (after is null || string.CompareOrdinal(row.Name, after.Name) > 0
                            || row.Name == after.Name && row.DefinitionId.CompareTo(after.DefinitionId) > 0))
                    .OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.DefinitionId).Take(take)]);

        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(
            IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct)
        {
            var matches = rows.Where(row => audiences.Contains(row.Audience))
                .OrderBy(row => row.Name, StringComparer.Ordinal)
                .ToArray();
            return Task.FromResult(PagedResult.Slice(matches, page));
        }

        public FormReading? Reading { get; init; }

        public Task<IReadOnlyList<FormDocumentCandidateRow>> ListDocumentCandidateVersionsAsync(
            IReadOnlyCollection<FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct, Guid? definitionId = null) =>
            Task.FromResult<IReadOnlyList<FormDocumentCandidateRow>>(Reading is { } reading
                ? [.. rows.Where(row => audiences.Contains(row.Audience) && (definitionId is null || row.DefinitionId == definitionId))
                    .Take(take).Select(row => new FormDocumentCandidateRow(row, reading))]
                : []);

        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(
            Guid? formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) =>
            Task.FromResult(rows.FirstOrDefault(row =>
                (formId == null || row.DefinitionId == formId) && row.VersionId == versionId && audiences.Contains(row.Audience)));

        public Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListNamesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();

        // Lo que la base dice de cada versión de la organización; un id que no está acá es ajeno o no existe.
        public List<FormVersionUsageRow> Usages { get; } = [];
        public int UsageReads { get; private set; }

        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(Guid formId, Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
        {
            UsageReads++;
            return Task.FromResult<IReadOnlyList<FormVersionUsageRow>>([.. Usages.Where(usage => versionIds.Contains(usage.VersionId))]);
        }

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
        public Task LockForCleanupAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCultures : IAccountCultureReader
    {
        public Task<string?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>("es-AR");
        public Task<string?> FindByVerifiedPhoneAsync(string phoneNumber, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
