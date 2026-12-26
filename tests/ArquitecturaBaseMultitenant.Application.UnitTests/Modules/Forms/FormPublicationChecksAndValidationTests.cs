using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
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

    [Theory]
    [InlineData(6, false, false, FormDraftErrors.TooManyFilesCode)]
    [InlineData(6, true, true, FormDraftErrors.TooManyFilesCode)]
    [InlineData(5, false, false, FormPublicationErrors.FilesUnavailableCode)]
    [InlineData(5, true, false, null)]
    public async Task Attachment_checks_validate_the_total_first_and_only_then_need_storage(
        int maximum, bool configured, bool appOnly, string? error)
    {
        var input = new FormDraftQuestionInput(null, FormQuestionType.Photo, "Foto", null, false,
            null, null, null, null, null, null, null, PhotoSource: FormPhotoSource.CameraOnly, MinFiles: 0, MaxFiles: maximum);
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [input, input], []).Value;
        var result = await new CreatorHarness { FileStorageConfigured = configured }.Policy.CheckDraftAsync(
            definition.Id, definition.Name, definition.Prefix, definition.ReadDraft(), 1, null, Ct, appOnly);

        Assert.Equal(error, result.Failure?.Code);
        if (result.Failure?.Code == FormDraftErrors.TooManyFilesCode)
        {
            Assert.Equal(10, result.Failure.Metadata!["limit"]);
            Assert.Equal(12, result.Failure.Metadata["length"]);
        }
    }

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

        var hashA = FormPublicationPolicy.ComputeContentHash(definitionA.Name, definitionA.ReadDraft());
        var hashB = FormPublicationPolicy.ComputeContentHash("Visita a cliente", draftWithSameField);

        Assert.Equal(64, hashA.Length);
        Assert.Equal(hashA, hashB);
        Assert.Equal(definitionA.ComputeContentHash(), hashA);
        var appOnly = draftWithSameField with { AppOnly = true };
        Assert.NotEqual(hashA, appOnly.ComputeContentHash("Visita a cliente"));
        Assert.DoesNotContain("appOnly", draftWithSameField.ToJson(), StringComparison.Ordinal);
        Assert.True(FormDraft.FromJson(appOnly.ToJson()).AppOnly);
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

        Assert.Empty(FormPublicationPolicy.BuildChanges(nextDraft, activeQuestions: null));

        var changes = FormPublicationPolicy.BuildChanges(nextDraft, activeQuestions);
        Assert.Equal(
            [
                (FormPublicationChangeKind.Changed, changedId, "Cantidad total"),
                (FormPublicationChangeKind.Added, addedId, "Conforme"),
                (FormPublicationChangeKind.Removed, removedId, "Vencimiento"),
            ],
            changes.Select(change => (change.Kind, change.FieldId, change.Label)));
    }

    /// <summary>
    /// Lección 6 de la E16: los filtros van en la versión. Cambiar un filtro es una pregunta cambiada en «Qué se publica» y otro
    /// contenido, una pregunta sin filtros es igual a una guardada antes de la E16, y la versión sellada y su forma estructurada
    /// los conservan.
    /// </summary>
    [Fact]
    public void Changing_a_recipient_filter_is_a_changed_question_and_the_sealed_version_keeps_the_filters()
    {
        var fieldId = Guid.CreateVersion7();
        var catalogId = Guid.CreateVersion7();
        var zone = Guid.CreateVersion7();
        var center = FormRecipientFilter.Fixed(zone, Guid.CreateVersion7().ToString("D"));
        var north = FormRecipientFilter.Fixed(zone, Guid.CreateVersion7().ToString("D"));
        FormDraftQuestion Ask(params FormRecipientFilter[] filters) => new(fieldId, FormQuestionType.Choice, "Sucursal", null, true,
            null, null, null, null, catalogId, null, [], filters.Length == 0 ? null : filters);
        static FormDraft Draft(FormDraftQuestion question) => new(FormDraft.CurrentFormat, FormAudience.Both, "Enviar", [question], []);

        Assert.Empty(FormPublicationPolicy.BuildChanges(Draft(Ask(center)), [Ask(center)]));
        var beforeE16 = FormDraft.QuestionsFromJson(
            $$"""[{"fieldId":"{{fieldId}}","type":"Choice","label":"Sucursal","required":true,"catalogId":"{{catalogId}}","options":[]}]""");
        Assert.Empty(FormPublicationPolicy.BuildChanges(Draft(Ask()), beforeE16));
        Assert.Equal([(FormPublicationChangeKind.Changed, fieldId)],
            FormPublicationPolicy.BuildChanges(Draft(Ask(center)), [Ask()]).Select(change => (change.Kind, change.FieldId)));
        Assert.Equal([(FormPublicationChangeKind.Changed, fieldId)],
            FormPublicationPolicy.BuildChanges(Draft(Ask(north)), [Ask(center)]).Select(change => (change.Kind, change.FieldId)));
        Assert.NotEqual(Draft(Ask(center)).ComputeContentHash("Pedido"), Draft(Ask(north)).ComputeContentHash("Pedido"));

        var definition = FormDefinition.Create("Pedido", "PED", FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.Choice, "Sucursal", null, true, null, null, null, null, catalogId, null,
                null, [center])], []).Value;
        var version = FormVersion.Seal(definition, 1, Guid.CreateVersion7(), NowUtc).Value;

        Assert.Equal([center], Assert.Single(version.ReadQuestions()).RecipientFilters!);
        Assert.Equal([new StructuredOptionFilter(zone, null, center.Value)],
            Assert.Single(FormStructuredVersionBuilder.ToStructuredVersion(version, "PED").Questions).Filters!);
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

        var check = await harness.Policy.CheckDraftAsync(Guid.CreateVersion7(), "", "VIS", draft, 1, null, Ct);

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

        var check = await harness.Policy.CheckDraftAsync(Guid.CreateVersion7(), "Visita", "VIS", draft, 1, null, Ct);

        Assert.NotNull(check.Failure);
        Assert.Contains(check.Issues, i => i.FieldId == qInactive && i.Code == FormDraftErrors.CatalogUnavailableCode);
        Assert.Contains(check.Issues, i => i.FieldId == qTooLargeChoice && i.Code == FormDraftErrors.CatalogTooLargeCode
            && i.Limit == 200 && i.Length == 205 && i.WhatsApp);
        Assert.Contains(check.Issues, i => i.FieldId == qTooLargeMulti && i.Code == FormDraftErrors.CatalogTooLargeCode
            && i.Limit == 20 && i.Length == 25 && i.WhatsApp);
        Assert.Contains(check.Issues, i => i.FieldId == qRemovedField && i.Code == FormDraftErrors.QuestionInvalidCode);
        Assert.Contains(check.Issues, i => i.FieldId == qEmptyTitle && i.Code == FormDraftErrors.CatalogPresentationInvalidCode);
        var appCheck = await harness.Policy.CheckDraftAsync(Guid.CreateVersion7(), "Visita", "VIS", draft, 1, null, Ct, appOnly: true);
        Assert.DoesNotContain(appCheck.Issues, issue => issue.Code == FormDraftErrors.CatalogTooLargeCode);
        Assert.Contains(appCheck.Issues, issue => issue.Code == FormDraftErrors.CatalogUnavailableCode);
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

        var check = await harness.Policy.CheckDraftAsync(Guid.CreateVersion7(), "Aplicación", "APL", draft, 1, null, Ct);

        Assert.NotNull(check.Failure);
        Assert.Equal(FormPublicationErrors.ChannelIssuesCode, check.Failure!.Code);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((q0, "WhatsApp.Flow.TextTooLong", 20, 24), (issue.FieldId, issue.Code, issue.Limit, issue.Length));
    }

    [Fact]
    public async Task Fixed_filters_count_what_they_leave_more_than_twenty_in_choose_several_blocks_and_none_left_only_warns()
    {
        var scenario = new FilterScenario(cold: 25, dry: 180);
        var cold = FormRecipientFilter.Fixed(scenario.KindField.Id, "Frío");

        // Lección 2: «elegir varias» con un fijo que deja 25 frena, con las que deja y el tope de 20.
        var several = await scenario.CheckAsync(FormAudience.Employees, scenario.Several(cold));
        Assert.Equal(FormDraftErrors.CatalogTooLargeCode, several.Failure?.Code);
        var tooLarge = Assert.Single(several.Issues);
        Assert.Equal(("questions.0.catalogId", FormDraftErrors.CatalogTooLargeCode, (int?)20, (int?)25),
            (tooLarge.Path, tooLarge.Code, tooLarge.Limit, tooLarge.Length));
        Assert.Empty(several.Warnings);

        // «Elegir una» con el mismo filtro entra, aunque el catálogo pase las 200: ni problema ni aviso.
        var one = await scenario.CheckAsync(FormAudience.Employees, scenario.One(cold));
        Assert.Null(one.Failure);
        Assert.Empty(one.Issues);
        Assert.Empty(one.Warnings);

        // Sin filtros, el catálogo de 205 frena como en la E14.
        var unfiltered = await scenario.CheckAsync(FormAudience.Employees, scenario.One());
        Assert.Contains(unfiltered.Issues, issue => issue.Code == FormDraftErrors.CatalogTooLargeCode && issue.Limit == 200 && issue.Length == 205);

        // Un fijo que no deja ninguna avisa sin frenar (157).
        var none = await scenario.CheckAsync(FormAudience.Employees, scenario.One(FormRecipientFilter.Fixed(scenario.KindField.Id, "Congelado")));
        Assert.Null(none.Failure);
        var warning = Assert.Single(none.Warnings);
        Assert.Equal((FormPublicationWarningCode.NoOptionsForRecipients, (int?)0), (warning.Code, warning.Max));
    }

    [Fact]
    public async Task A_recipient_filter_publishes_a_catalog_over_the_limit_and_warns_the_maximum_only_past_the_limit_or_at_zero()
    {
        var scenario = new FilterScenario(cold: 25, dry: 180);
        var byZone = FormRecipientFilter.Recipient(scenario.ZoneField.Id, scenario.Zone.Id);
        var harness = scenario.Harness;

        // 205 opciones y un filtro según quien lo recibe: se publica. El máximo entra, así que solo se dice quiénes no tienen la zona.
        harness.Counts = _ => new FormOfferOptionCounts(180, "Sur", new Dictionary<Guid, int> { [scenario.Zone.Id] = 2 });
        var fits = await scenario.CheckAsync(FormAudience.Employees, scenario.One(byZone));
        Assert.Null(fits.Failure);
        Assert.Empty(fits.Issues);
        var people = Assert.Single(fits.Warnings);
        Assert.Equal((FormPublicationWarningCode.PeopleWithoutData, (int?)2, "Zona"), (people.Code, people.People, people.DataName));
        var query = harness.CountQueries[^1];
        Assert.Equal((scenario.ProvidersId, (string?)null), (query.CatalogId, query.Match));
        Assert.Equal(new FormOfferRecipientField("zona", scenario.Zone.Id, scenario.ZonesId), Assert.Single(query.RecipientFields));
        Assert.Equal(FormLimits.MaxCatalogChoiceOptions, harness.CatalogReader.BatchTakes[^1].Take);

        // Pasa el límite: «Como mucho 240 opciones por persona (Centro), de un límite de 200.», con los fijos en la cuenta.
        harness.Counts = _ => new FormOfferOptionCounts(240, "Centro", new Dictionary<Guid, int> { [scenario.Zone.Id] = 0 });
        var over = await scenario.CheckAsync(FormAudience.Employees,
            scenario.One(byZone, FormRecipientFilter.Fixed(scenario.KindField.Id, "Frío")));
        Assert.Null(over.Failure);
        var maximum = Assert.Single(over.Warnings);
        Assert.Equal((FormPublicationWarningCode.MaxOptionsPerRecipient, (int?)240, "Centro", (int?)200),
            (maximum.Code, maximum.Max, maximum.MaxLabel, maximum.Limit));
        Assert.NotNull(harness.CountQueries[^1].Match);

        // En «elegir varias» el límite es 20, y pasarlo también solo avisa.
        harness.Counts = _ => new FormOfferOptionCounts(25, "Norte", new Dictionary<Guid, int>());
        var several = await scenario.CheckAsync(FormAudience.Employees, scenario.Several(byZone));
        Assert.Null(several.Failure);
        Assert.Equal((FormPublicationWarningCode.MaxOptionsPerRecipient, (int?)25, (int?)20),
            (several.Warnings[0].Code, several.Warnings[0].Max, several.Warnings[0].Limit));

        // Da cero: «Con estos filtros nadie ve ninguna opción.», y las personas sin la zona.
        harness.Counts = _ => new FormOfferOptionCounts(0, null, new Dictionary<Guid, int> { [scenario.Zone.Id] = 3 });
        var zero = await scenario.CheckAsync(FormAudience.Employees, scenario.One(byZone));
        Assert.Null(zero.Failure);
        Assert.Equal([FormPublicationWarningCode.NoOptionsForRecipients, FormPublicationWarningCode.PeopleWithoutData],
            zero.Warnings.Select(warning => warning.Code));
        Assert.Equal(3, zero.Warnings[1].People);
    }

    [Fact]
    public async Task By_recipient_blocks_a_customers_only_form_warns_for_both_and_a_broken_filter_blocks_at_its_place()
    {
        var scenario = new FilterScenario(cold: 2, dry: 2);
        var byZone = FormRecipientFilter.Recipient(scenario.ZoneField.Id, scenario.Zone.Id);
        var cold = FormRecipientFilter.Fixed(scenario.KindField.Id, "Frío");
        scenario.Harness.Counts = _ => new FormOfferOptionCounts(2, "Norte", new Dictionary<Guid, int>());

        // Solo para clientes: un cliente no tiene datos (42), así que frena, sin contar nada.
        var customers = await scenario.CheckAsync(FormAudience.Customers, scenario.One(byZone));
        Assert.Equal(FormDraftErrors.RecipientFilterForCustomersCode, customers.Failure?.Code);
        Assert.Equal("questions.0", Assert.Single(customers.Issues).Path);
        Assert.Empty(scenario.Harness.CountQueries);

        // Un filtro fijo sí se le manda a un cliente.
        var fixedForCustomers = await scenario.CheckAsync(FormAudience.Customers, scenario.One(cold));
        Assert.Null(fixedForCustomers.Failure);
        Assert.Empty(fixedForCustomers.Warnings);

        // Para los dos: se publica, con el aviso de que a un cliente no se le va a poder mandar.
        var both = await scenario.CheckAsync(FormAudience.Both, scenario.One(byZone));
        Assert.Null(both.Failure);
        Assert.Equal([FormPublicationWarningCode.NotForCustomers], both.Warnings.Select(warning => warning.Code));

        // Un dato que se dio de baja: el filtro dejó de funcionar y frena en su lugar.
        scenario.Harness.PersonData.Clear();
        var broken = await scenario.CheckAsync(FormAudience.Employees, scenario.One(cold, byZone));
        Assert.Equal(FormDraftErrors.RecipientFilterInvalidCode, broken.Failure?.Code);
        var issue = Assert.Single(broken.Issues);
        Assert.Equal(("questions.0.recipientFilters.1", FormDraftErrors.RecipientFilterInvalidCode), (issue.Path, issue.Code));
        Assert.Empty(broken.Warnings);
    }

    [Fact]
    public async Task Validators_and_options_reject_invalid_inputs()
    {
        var createValidator = new CreateFormPublicationRequestValidator();
        Assert.False((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), "", null), Ct)).IsValid);
        Assert.False((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), new string('a', 65), null), Ct)).IsValid);
        Assert.True((await createValidator.ValidateAsync(new CreateFormPublicationRequest(Guid.NewGuid(), new string('a', 64), null), Ct)).IsValid);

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

    /// <summary>
    /// Proveedores con dos campos «Filtro», la zona (de un catálogo) y el rubro: <c>cold</c> del norte y «Frío», y <c>dry</c> del sur
    /// y «Seco»; y el dato activo «Zona», con la misma fuente que el campo (E16).
    /// </summary>
    private sealed class FilterScenario
    {
        public CreatorHarness Harness { get; } = new();
        public Guid ZonesId { get; } = Guid.CreateVersion7();
        public Guid ProvidersId { get; } = Guid.CreateVersion7();
        public FormCatalogField ZoneField { get; }
        public FormCatalogField KindField { get; } = new(Guid.CreateVersion7(), "rubro", "Rubro", FormCatalogFieldType.Text, null, false,
            false, null, null, null, 1, true, FormCatalogFieldRole.Filter);
        public FormPersonDataActiveRow Zone { get; }

        public FilterScenario(int cold, int dry)
        {
            ZoneField = new(Guid.CreateVersion7(), "zona", "Zona", FormCatalogFieldType.Catalog, ZonesId, false, false, null, null, null, 0,
                true, FormCatalogFieldRole.Filter);
            Zone = new FormPersonDataActiveRow(Guid.CreateVersion7(), "Zona", FormPersonDataType.Catalog, ZonesId, "zona");
            Harness.PersonData.Add(Zone);
            var north = Guid.CreateVersion7();
            var south = Guid.CreateVersion7();
            Harness.AddManualCatalog(ProvidersId, "Proveedores",
                [.. Enumerable.Range(0, cold + dry).Select(index => Provider(index, index < cold ? north : south, index < cold ? "Frío" : "Seco"))],
                fields: [ZoneField, KindField]);
        }

        public FormDraftQuestion One(params FormRecipientFilter[] filters) =>
            new(Guid.CreateVersion7(), FormQuestionType.Choice, "Proveedor", null, true, null, null, null, null, ProvidersId, null, [],
                filters.Length == 0 ? null : filters);

        public FormDraftQuestion Several(params FormRecipientFilter[] filters) =>
            new(Guid.CreateVersion7(), FormQuestionType.MultiChoice, "Proveedores", null, true, null, null, 1, 3, ProvidersId, null, [],
                filters.Length == 0 ? null : filters);

        public Task<FormDraftPublicationCheck> CheckAsync(FormAudience audience, FormDraftQuestion question) =>
            Harness.Policy.CheckDraftAsync(Guid.CreateVersion7(), "Visita", "VIS",
                new FormDraft(FormDraft.CurrentFormat, audience, "Enviar", [question], []), 1, null, Ct);

        private static FormCatalogStoredItemRow Provider(int position, Guid zone, string kind) =>
            new(Guid.CreateVersion7(), $"P{position}", $"P{position}", $"Proveedor {position + 1}", null, null, position, true,
                $$"""{"zona": "{{zone:D}}", "rubro": "{{kind}}"}""");
    }

    private sealed class CreatorHarness
    {
        public FormOfferBuilderTests.FakeCatalogReader CatalogReader { get; } = new();
        public List<StructuredFormIssue> ChannelIssues { get; } = [];
        public bool FileStorageConfigured { get; init; } = true;

        /// <summary>Los datos activos de las personas (E16).</summary>
        public List<FormPersonDataActiveRow> PersonData { get; } = [];

        /// <summary>
        /// La cuenta por combinación de la base (B9, precisión 7); sin ella, las opciones que dejan los fijos, sin personas.
        /// </summary>
        public Func<FormOfferOptionCountQuery, FormOfferOptionCounts>? Counts { get; set; }

        public List<FormOfferOptionCountQuery> CountQueries { get; } = [];

        public FormPublicationPolicy Policy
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
                var personData = InterfaceStub.Of<IFormPersonDataReader>(new()
                {
                    [nameof(IFormPersonDataReader.ListActiveAsync)] = _ =>
                        Task.FromResult<IReadOnlyList<FormPersonDataActiveRow>>([.. PersonData]),
                    [nameof(IFormPersonDataReader.CountOfferOptionsAsync)] = args => CountAsync((FormOfferOptionCountQuery)args[0]!),
                });
                var recipientFilters = new FormPublicationFiltersPolicy(new FormOfferFilterResolver(CatalogReader, personData), personData);
                return new FormPublicationPolicy(CatalogReader, filtersPolicy, presentations, values, recipientFilters,
                    new FormFilePublicationPolicy(new FileStorage(FileStorageConfigured), new StubChannel(ChannelIssues)),
                    new NoPermissions(), new FormLogicPolicy(referenceCatalog, InterfaceStub.Of<IFormCatalogRepository>([]), CatalogReader,
                        new EmptyMembers(), new EmptyContacts()));
            }
        }

        private async Task<FormOfferOptionCounts> CountAsync(FormOfferOptionCountQuery query)
        {
            CountQueries.Add(query);
            if (Counts is not null) return Counts(query);
            var count = query.Match is null
                ? (CatalogReader.Items.GetValueOrDefault(query.CatalogId) ?? []).Count(item => item.IsActive)
                : (await CatalogReader.ListMatchingActiveItemBatchAsync(query.CatalogId, [], query.Match, int.MaxValue, Ct)).Count;
            return new FormOfferOptionCounts(count, null, new Dictionary<Guid, int>());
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

    private sealed record FileStorage(bool IsConfigured) : IFileStorageStatus;

    private sealed class StubChannel(IReadOnlyList<StructuredFormIssue> issues) : IStructuredFormChannel
    {
        public bool IsAvailable => true;
        public Task<bool> HasConnectedNumberAsync(CancellationToken ct) => Task.FromResult(true);
        public Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct) => Task.FromResult(false);
        public StructuredFormCheck Check(StructuredFormVersion version) => new(issues);
        public Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct) => throw new NotSupportedException();
        public Task StageDiscardAsync(Guid publicationId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) => throw new NotSupportedException();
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
        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesMatchingAsync(string search, IReadOnlyCollection<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MemberDirectoryAccountRow>> ListAccountsMatchingAsync(string search, IReadOnlyCollection<Guid> userIds, CancellationToken ct) => throw new NotSupportedException();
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
        public Task<IReadOnlyList<StructuredContactName>> ListNamesMatchingAsync(string search, IReadOnlyCollection<Guid> contactIds, CancellationToken ct) => throw new NotSupportedException();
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
        public Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListNamesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(Guid formId, Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId, IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByFiltersAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(Guid? formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
    }
}
