using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormPublicationChecksAndValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime NowUtc = new(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Canonical_content_hash_is_deterministic_ignores_prefix_and_omits_empty_titles()
    {
        var definitionA = FormDefinition.Create(
            "  Visita a cliente  ",
            "VIS",
            FormAudience.Both,
            "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, null)],
            []).Value;

        var qId = definitionA.ReadDraft().Questions[0].FieldId;
        var definitionSameContentDifferentPrefix = FormDefinition.Create(
            "Visita a cliente",
            "OTRO",
            FormAudience.Both,
            "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, null)],
            []).Value;

        // Igualando el FieldId para comparar exactamente el mismo borrador con otro prefijo.
        var draftWithSameField = new FormDraft(
            FormDraft.CurrentFormat,
            FormAudience.Both,
            "Enviar",
            [new FormDraftQuestion(qId, FormQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, [])],
            []);

        var hashA = FormVersionCreator.ComputeContentHash(definitionA.Name, definitionA.ReadDraft());
        var hashB = FormVersionCreator.ComputeContentHash("Visita a cliente", draftWithSameField);

        Assert.Equal(64, hashA.Length);
        Assert.Equal(hashA, hashB);
        Assert.Equal(definitionA.ComputeContentHash(), hashA);
        Assert.NotEqual(hashA, definitionSameContentDifferentPrefix.ComputeContentHash());
    }

    [Fact]
    public void Build_changes_is_empty_for_first_publication_and_reports_added_changed_and_removed_against_active_version()
    {
        var keptId = Guid.CreateVersion7();
        var changedId = Guid.CreateVersion7();
        var removedId = Guid.CreateVersion7();
        var addedId = Guid.CreateVersion7();

        var activeQuestions = new[]
        {
            new FormDraftQuestion(keptId, FormQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, []),
            new FormDraftQuestion(changedId, FormQuestionType.Number, "Cantidad", null, true, null, 0, null, null, null, null, []),
            new FormDraftQuestion(removedId, FormQuestionType.Date, "Vencimiento", null, false, null, null, null, null, null, null, []),
        };

        var nextDraft = new FormDraft(
            FormDraft.CurrentFormat,
            FormAudience.Both,
            "Enviar",
            [
                new FormDraftQuestion(keptId, FormQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, []),
                new FormDraftQuestion(changedId, FormQuestionType.Number, "Cantidad total", null, true, null, 2, null, null, null, null, []),
                new FormDraftQuestion(addedId, FormQuestionType.YesNo, "Conforme", null, true, null, null, null, null, null, null, []),
            ],
            []);

        Assert.Empty(FormVersionCreator.BuildChanges(nextDraft, activeQuestions: null));

        var changes = FormVersionCreator.BuildChanges(nextDraft, activeQuestions);
        Assert.Equal(
            [
                (FormPublicationChangeKind.Changed, changedId, "Cantidad total"),
                (FormPublicationChangeKind.Added, addedId, "Conforme"),
                (FormPublicationChangeKind.Removed, removedId, "Vencimiento"),
            ],
            changes.Select(change => (change.Kind, change.FieldId, change.Label)));
    }

    [Fact]
    public async Task Check_draft_reports_incomplete_questions_options_and_titles_without_questions_below()
    {
        var harness = new CreatorHarness();
        var q0 = Guid.CreateVersion7();
        var q1 = Guid.CreateVersion7();
        var c0 = Guid.CreateVersion7();
        var t0 = Guid.CreateVersion7();
        var t1 = Guid.CreateVersion7();
        var t2 = Guid.CreateVersion7();

        var draft = new FormDraft(
            FormDraft.CurrentFormat,
            FormAudience.Employees,
            "",
            [
                new FormDraftQuestion(q0, FormQuestionType.ShortText, "", null, true, null, null, null, null, null, null, []),
                new FormDraftQuestion(q1, FormQuestionType.Choice, "Motivo", null, true, null, null, null, null, null, null,
                    [new FormDraftChoice(c0, "")]),
            ],
            [
                new FormDraftTitle(t0, "Sección pegada a la siguiente", 1),
                new FormDraftTitle(t1, "", 1),
                new FormDraftTitle(t2, "Al final sin preguntas", 2),
            ]);

        var check = await harness.Creator.CheckDraftAsync(Guid.CreateVersion7(), "", "VIS", draft, 1, null, Ct);

        Assert.NotNull(check.Failure);
        Assert.Equal(FormPublicationErrors.IncompleteCode, check.Failure!.Code);
        Assert.Contains(check.Issues, issue => issue.Path == "name" && issue.Code == FormPublicationErrors.IncompleteCode);
        Assert.Contains(check.Issues, issue => issue.Path == "submitLabel" && issue.Code == FormPublicationErrors.IncompleteCode);
        Assert.Contains(check.Issues, issue => issue.FieldId == q0 && issue.Path == "questions.0.label");
        Assert.Contains(check.Issues, issue => issue.FieldId == q1 && issue.ChoiceId == c0 && issue.Path == "questions.1.options.0.label");
        Assert.Contains(check.Issues, issue => issue.TitleId == t0 && issue.Path == "titles.0.start");
        Assert.Contains(check.Issues, issue => issue.TitleId == t1 && issue.Path == "titles.1.text");
        Assert.Contains(check.Issues, issue => issue.TitleId == t2 && issue.Path == "titles.2.start");
    }

    [Fact]
    public async Task Check_draft_reports_catalog_unavailable_too_large_invalid_own_presentation_and_empty_item_presentation()
    {
        var harness = new CreatorHarness();
        var inactiveId = Guid.CreateVersion7();
        var tooLargeChoiceId = Guid.CreateVersion7();
        var tooLargeMultiId = Guid.CreateVersion7();
        var removedFieldCatalogId = Guid.CreateVersion7();
        var emptyTitleCatalogId = Guid.CreateVersion7();
        var activeField = new FormCatalogField(
            Guid.CreateVersion7(), "zona", "Zona", FormCatalogFieldType.Text, null, false, false, null, null, null, 0, true);

        harness.AddManualCatalog(inactiveId, "Inactivo", activeItems: 3, isActive: false);
        harness.AddManualCatalog(tooLargeChoiceId, "Repuestos", activeItems: 205);
        harness.AddManualCatalog(tooLargeMultiId, "Fallas", activeItems: 25);
        harness.AddManualCatalog(removedFieldCatalogId, "Proveedores", activeItems: 2, fields: [activeField]);
        harness.AddManualCatalog(
            emptyTitleCatalogId,
            "Clientes",
            [new FormCatalogStoredItemRow(Guid.CreateVersion7(), "C1", "C1", "Acme", null, null, 0, true, "{}")],
            fields: [activeField],
            presentation: new FormCatalogPresentation([FormCatalogPresentation.Field(activeField.Id)], []));

        var qInactive = Guid.CreateVersion7();
        var qTooLargeChoice = Guid.CreateVersion7();
        var qTooLargeMulti = Guid.CreateVersion7();
        var qRemovedField = Guid.CreateVersion7();
        var qEmptyTitle = Guid.CreateVersion7();

        var draft = new FormDraft(
            FormDraft.CurrentFormat,
            FormAudience.Both,
            "Enviar",
            [
                new FormDraftQuestion(qInactive, FormQuestionType.Choice, "Catálogo de baja", null, true, null, null, null, null, inactiveId, null, []),
                new FormDraftQuestion(qTooLargeChoice, FormQuestionType.Choice, "Repuesto", null, true, null, null, null, null, tooLargeChoiceId, null, []),
                new FormDraftQuestion(qTooLargeMulti, FormQuestionType.MultiChoice, "Fallas", null, true, null, null, 1, 3, tooLargeMultiId, null, []),
                new FormDraftQuestion(qRemovedField, FormQuestionType.Choice, "Proveedor", null, true, null, null, null, null, removedFieldCatalogId,
                    new FormCatalogPresentation([FormCatalogPresentation.Field(Guid.CreateVersion7())], []), []),
                new FormDraftQuestion(qEmptyTitle, FormQuestionType.Choice, "Cliente", null, true, null, null, null, null, emptyTitleCatalogId, null, []),
            ],
            []);

        var check = await harness.Creator.CheckDraftAsync(Guid.CreateVersion7(), "Visita", "VIS", draft, 1, null, Ct);

        Assert.NotNull(check.Failure);
        Assert.Contains(check.Issues, i => i.FieldId == qInactive && i.Code == FormDraftErrors.CatalogUnavailableCode);
        Assert.Contains(check.Issues, i => i.FieldId == qTooLargeChoice && i.Code == FormDraftErrors.CatalogTooLargeCode && i.Limit == 200 && i.Length == 205);
        Assert.Contains(check.Issues, i => i.FieldId == qTooLargeMulti && i.Code == FormDraftErrors.CatalogTooLargeCode && i.Limit == 20 && i.Length == 25);
        Assert.Contains(check.Issues, i => i.FieldId == qRemovedField && i.Code == FormDraftErrors.QuestionInvalidCode);
        Assert.Contains(check.Issues, i => i.FieldId == qEmptyTitle && i.Code == FormDraftErrors.CatalogPresentationInvalidCode);
    }

    [Fact]
    public async Task Check_draft_forwards_channel_issues_with_utf16_limits_and_lengths()
    {
        var harness = new CreatorHarness();
        var q0 = Guid.CreateVersion7();
        harness.ChannelIssues.Add(new StructuredFormIssue(q0, null, null, "questions.0.label", "WhatsApp.Flow.TextTooLong", Limit: 20, Length: 24));

        var draft = new FormDraft(
            FormDraft.CurrentFormat,
            FormAudience.Both,
            "Enviar",
            [new FormDraftQuestion(q0, FormQuestionType.Number, "Hectáreas aplicadas (ha)", null, true, null, 2, null, null, null, null, [])],
            []);

        var check = await harness.Creator.CheckDraftAsync(Guid.CreateVersion7(), "Aplicación", "APL", draft, 1, null, Ct);

        Assert.NotNull(check.Failure);
        Assert.Equal(FormPublicationErrors.ChannelIssuesCode, check.Failure!.Code);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((q0, "WhatsApp.Flow.TextTooLong", 20, 24), (issue.FieldId, issue.Code, issue.Limit, issue.Length));
    }

    [Fact]
    public async Task Validators_and_options_reject_invalid_inputs()
    {
        var createValidator = new CreateFormPublicationRequestValidator();
        Assert.False((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), ""), Ct)).IsValid);
        Assert.False((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), new string('a', 65)), Ct)).IsValid);
        Assert.True((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), new string('a', 64)), Ct)).IsValid);

        var resolveValidator = new ResolveFormPublicationRequestValidator();
        Assert.False((await resolveValidator.ValidateAsync(new ResolveFormPublicationRequest(Guid.NewGuid(), Guid.NewGuid(), null), Ct)).IsValid);
        Assert.False((await resolveValidator.ValidateAsync(
            new ResolveFormPublicationRequest(Guid.NewGuid(), Guid.NewGuid(), (FormPublicationResolutionOutcome)99), Ct)).IsValid);
        Assert.True((await resolveValidator.ValidateAsync(
            new ResolveFormPublicationRequest(Guid.NewGuid(), Guid.NewGuid(), FormPublicationResolutionOutcome.Published), Ct)).IsValid);

        Assert.True(FormsOptions.IsValid(new FormsOptions()));
        Assert.False(FormsOptions.IsValid(new FormsOptions { MetaCalls = new FormMetaCallOptions { PerOrganizationPerMinute = 0 } }));
    }

    [Fact]
    public async Task Notification_source_emits_failed_publications_only_for_business_with_publish_permission_and_feature_enabled()
    {
        var publicationId = Guid.CreateVersion7();
        var formId = Guid.CreateVersion7();
        var reader = new StubFailedPublicationsReader([new FormFailedPublicationRow(publicationId, formId, "Visita a cliente", 4, NowUtc)]);

        var enabledSource = new FormPublicationNotificationSource(reader, new StubFeatureService(enabled: true));
        var disabledSource = new FormPublicationNotificationSource(reader, new StubFeatureService(enabled: false));

        Assert.Empty(await enabledSource.ListAsync(new NotificationContext(Guid.NewGuid(), Access.Consumer, [Permissions.Forms.Publish]), Ct));
        Assert.Empty(await enabledSource.ListAsync(new NotificationContext(Guid.NewGuid(), Access.Business, [Permissions.Forms.Read]), Ct));
        Assert.Empty(await disabledSource.ListAsync(new NotificationContext(Guid.NewGuid(), Access.Business, [Permissions.Forms.Publish]), Ct));

        var item = Assert.Single(await enabledSource.ListAsync(new NotificationContext(Guid.NewGuid(), Access.Business, [Permissions.Forms.Publish]), Ct));
        Assert.Equal($"formPublicationFailed:{publicationId:D}", item.Id);
        Assert.Equal("formPublicationFailed", item.Kind);
        Assert.Equal("Visita a cliente", item.Params["formName"]);
        Assert.Equal("4", item.Params["versionNumber"]);
        Assert.Equal($"/org/formularios/{formId:D}", item.Link);
        Assert.Equal(NowUtc, item.OccurredAtUtc);
        Assert.False(item.Read);
    }

    private sealed class CreatorHarness
    {
        public FakeCatalogReader CatalogReader { get; } = new();
        public List<StructuredFormIssue> ChannelIssues { get; } = [];

        public FormVersionCreator Creator
        {
            get
            {
                var referenceCatalog = new JsonReferenceDataCatalog();
                var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc));
                var formatter = new DisplayFormatter(referenceCatalog, referenceCatalog, referenceCatalog, referenceCatalog,
                    referenceCatalog, new LibPhoneNumberDisplayFormatter(), new TimeZoneService(clock), clock);
                var values = new FormCatalogFieldValuePolicy(formatter);
                var presentations = new FormCatalogPresentationBuilder(CatalogReader, values);
                var filtersPolicy = new FormCatalogFiltersPolicy(new EmptyMembers(), new EmptyContacts(), new NoPermissions(), new NoCurrentUser());
                return new FormVersionCreator(new NoopCatalogRepository(), CatalogReader, filtersPolicy, presentations, values,
                    new StubChannel(ChannelIssues), new StubActorFactory());
            }
        }

        public void AddManualCatalog(Guid id, string name, int activeItems, bool isActive = true, FormCatalogField[]? fields = null)
        {
            var items = Enumerable.Range(0, activeItems)
                .Select(i => new FormCatalogStoredItemRow(Guid.CreateVersion7(), $"C{i + 1}", $"C{i + 1}", $"Opción {i + 1}", null, null, i, true, "{}"))
                .ToArray();
            AddManualCatalog(id, name, items, isActive, fields);
        }

        public void AddManualCatalog(Guid id, string name, FormCatalogStoredItemRow[] items, bool isActive = true,
            FormCatalogField[]? fields = null, FormCatalogPresentation? presentation = null)
        {
            CatalogReader.Catalogs[id] = new FormCatalogStoredRow(id, name, null, FormCatalogSource.Manual, FormCatalogValueType.Text, null,
                isActive, items.Length, items.Count(item => item.IsActive), NowUtc, null, 1);
            CatalogReader.Items[id] = [.. items];
            CatalogReader.Presentations[id] = new FormCatalogPresentationRow(
                FormCatalogField.ToJson(fields ?? []),
                (presentation ?? FormCatalogPresentation.Default).ToJson());
        }
    }

    private sealed class FakeCatalogReader : IFormCatalogReader
    {
        public Dictionary<Guid, FormCatalogStoredRow> Catalogs { get; } = [];
        public Dictionary<Guid, List<FormCatalogStoredItemRow>> Items { get; } = [];
        public Dictionary<Guid, FormCatalogPresentationRow> Presentations { get; } = [];

        public Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult(Catalogs.GetValueOrDefault(catalogId));

        public Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult(Presentations.GetValueOrDefault(catalogId));

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId,
            IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take, CancellationToken ct)
        {
            var list = Items.GetValueOrDefault(catalogId) ?? [];
            return Task.FromResult<IReadOnlyList<FormCatalogStoredItemRow>>([.. list.Where(item => item.IsActive).Take(take)]);
        }

        public Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId, IReadOnlyCollection<string> normalizedTexts, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId, IReadOnlyCollection<string> searches, int perSearch, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NoopCatalogRepository : IFormCatalogRepository
    {
        public Task LockAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => Task.CompletedTask;
        public Task LockWithSourcesAsync(Guid catalogId, IReadOnlyCollection<Guid> requestedSourceIds, CancellationToken ct) => Task.CompletedTask;
        public Task LockAllWithSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<FormCatalog>> ListByIdsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsAcrossCatalogsAsync(IReadOnlyCollection<Guid> catalogIds, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalog?> GetByIdAsync(Guid catalogId, uint expectedVersion, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsByPositionsAsync(Guid catalogId, IReadOnlyCollection<int> positions, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListActiveItemsByFieldValuesAsync(Guid catalogId, string key, IReadOnlyCollection<string> upperValues, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsFieldSourceAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListItemsUsedByOptionsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListAllItemsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountItemsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int?> FindLastPositionAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(FormCatalog catalog) => throw new NotSupportedException();
        public void Add(FormCatalogItem item) => throw new NotSupportedException();
        public void MarkUpdated(FormCatalog catalog) => throw new NotSupportedException();
        public void Remove(FormCatalogItem item) => throw new NotSupportedException();
    }

    private sealed class StubChannel(IReadOnlyList<StructuredFormIssue> issues) : IStructuredFormChannel
    {
        public bool IsAvailable => true;
        public Task<bool> HasConnectedNumberAsync(CancellationToken ct) => Task.FromResult(true);
        public Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct) => Task.FromResult(false);
        public StructuredFormCheck Check(StructuredFormVersion version) => new(issues);
        public Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StubActorFactory : IExecutionActorFactory
    {
        public Task<Result<ExecutionActor>> CaptureAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new ExecutionActor(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), "es-AR", "America/Argentina/Buenos_Aires")));

        public Task<Result<ExecutionActor>> RevalidateAsync(ExecutionActor actor, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(actor));
    }

    private sealed class EmptyMembers : IMemberDirectoryReader
    {
        public Task<MemberDirectoryResponse> ListAsync(MemberDirectoryQuery query, CancellationToken ct) => Task.FromResult(new MemberDirectoryResponse([], 0, false));
        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListRolesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([]);
        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([]);
        public Task<MemberDirectorySampleRow?> FindSampleAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectorySampleRow>> ListSamplesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectoryNameRow>> ListRolesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectoryNameRow>> ListCompaniesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MemberDirectoryAccountRow>> ListAccountsMatchingAsync(string search, int limit, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class EmptyContacts : IStructuredContactSource
    {
        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(true);
        public Task<bool> IsRestrictedForCurrentUserAsync(CancellationToken ct) => Task.FromResult(false);
        public Task<StructuredContactPage> ListAsync(StructuredContactQuery query, CancellationToken ct) => Task.FromResult(new StructuredContactPage([], 0, false));
        public Task<StructuredContact?> FindAsync(Guid contactId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<StructuredContact>> ListPageAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<StructuredContactTag>> ListTagsAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListNamesByIdAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StructuredContactName>> ListNamesMatchingAsync(string search, int limit, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NoPermissions : IPermissionService
    {
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ArquitecturaBaseMultitenant.Application.Models.Roles.BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(ArquitecturaBaseMultitenant.Application.Models.Roles.BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoCurrentUser : ICurrentUser
    {
        public Guid? UserId => null;
        public Access? Access => null;
    }

    private sealed class StubFeatureService(bool enabled) : IFeatureService
    {
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) => Task.FromResult(enabled);
        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubFailedPublicationsReader(IReadOnlyList<FormFailedPublicationRow> failed) : IFormReader
    {
        public Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormFailedPublicationRow>>([.. failed.Take(limit)]);

        public Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId, IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(Guid formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
    }
}
