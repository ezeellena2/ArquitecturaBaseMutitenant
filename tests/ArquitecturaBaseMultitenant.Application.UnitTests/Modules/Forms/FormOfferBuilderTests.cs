using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;
using CatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// El armado de la oferta de una pregunta «De un catálogo» (E14, B4, §6b.2 y §10): lee una fila más que el tope (<c>201</c> en
/// «elegir una», <c>21</c> en «elegir varias») sin traer todo el catálogo, reporta los cinco problemas de <see cref="FormOfferErrors"/>,
/// aplica la presentación del catálogo o la propia de la pregunta, corta nombres largos con <see cref="FormOptionTitle"/> poniendo el
/// nombre completo primero en el detalle y respeta «Sin incluir a quien lo recibe». Con filtros por destinatario (E16, B8) filtra en la
/// base antes del tope para el miembro real, y frena con el dato que falta, el filtro que dejó de funcionar o un cliente; la vista
/// oficial usa solo los filtros fijos (176).
/// </summary>
public sealed class FormOfferBuilderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime NowUtc = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Manual_choice_and_multichoice_read_one_more_than_the_limit_and_report_too_many_options()
    {
        var choiceCatalogId = Guid.NewGuid();
        var multiCatalogId = Guid.NewGuid();
        var harness = new OfferTestHarness();
        harness.AddManualCatalog(choiceCatalogId, "Repuestos", totalActive: 500);
        harness.AddManualCatalog(multiCatalogId, "Fallas", totalActive: 100);

        var choiceFieldId = Guid.NewGuid();
        var multiFieldId = Guid.NewGuid();
        var version = Version(
            CatalogChoice(choiceFieldId, "Repuesto", choiceCatalogId, required: true),
            CatalogMultiChoice(multiFieldId, "Fallas", multiCatalogId, min: 1, max: 5));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        Assert.False(result.CanSend);
        Assert.Equal(FormOfferErrors.TooManyOptions, result.FirstError());
        // El problema lleva el tope que pasó (200 o 20), así la pantalla no lo deduce de la cantidad.
        Assert.Equal(
            [(choiceFieldId, FormOfferErrors.TooManyOptionsCode, (int?)FormLimits.MaxCatalogChoiceOptions),
                (multiFieldId, FormOfferErrors.TooManyOptionsCode, (int?)FormLimits.MaxMultiChoiceOptions)],
            result.Problems.Select(problem => (problem.FieldId!.Value, problem.Code, problem.MaxOptions)));
        Assert.Equal([(choiceFieldId, 500), (multiFieldId, 100)],
            result.OptionCounts.Select(count => (count.FieldId, count.Count)));

        // Lee exactamente 201 en «elegir una» y 21 en «elegir varias», nunca las 500 ni las 100 opciones.
        Assert.Equal([(choiceCatalogId, 201), (multiCatalogId, 21)], harness.CatalogReader.BatchTakes);
    }

    [Fact]
    public async Task Filtered_catalog_over_the_limit_reports_the_limit_of_each_question_and_no_limit_on_other_problems()
    {
        var catalogId = Guid.NewGuid();
        var harness = new OfferTestHarness();
        for (var i = 0; i < FormLimits.MaxMultiChoiceOptions + 1; i++)
            harness.Members.Add(new MemberDirectoryRow(Guid.NewGuid(), $"Técnico {i:00}", ["Norte"]));
        harness.AddMembersCatalog(catalogId, "Técnicos", new CatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: false, null, null, null));

        var choiceId = Guid.NewGuid();
        var multiId = Guid.NewGuid();
        var fewId = Guid.NewGuid();
        var version = Version(
            CatalogChoice(choiceId, "Técnico", catalogId, required: true),
            CatalogMultiChoice(multiId, "Técnicos de guardia", catalogId, min: 1, max: 5),
            CatalogChoice(fewId, "Sin catálogo", Guid.NewGuid(), required: true));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        // «Elegir una» entra con 21; «elegir varias» pasa su tope de 20, y el problema lo dice. Otro problema no lleva tope.
        Assert.Equal(
            [(multiId, FormOfferErrors.TooManyOptionsCode, (int?)FormLimits.MaxMultiChoiceOptions),
                (fewId, FormOfferErrors.CatalogUnavailableCode, (int?)null)],
            result.Problems.Select(problem => (problem.FieldId!.Value, problem.Code, problem.MaxOptions)));
        Assert.Equal(FormLimits.MaxMultiChoiceOptions + 1, result.Offers[choiceId].Count);
    }

    [Fact]
    public async Task Multi_choice_below_minimum_reports_too_few_options_with_min_selections()
    {
        var catalogId = Guid.NewGuid();
        var harness = new OfferTestHarness();
        harness.AddManualCatalog(catalogId, "Equipos", totalActive: 2);

        var fieldId = Guid.NewGuid();
        var version = Version(CatalogMultiChoice(fieldId, "Equipos revisados", catalogId, min: 3, max: 5));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        var problem = Assert.Single(result.Problems);
        Assert.Equal(fieldId, problem.FieldId);
        Assert.Equal("Equipos revisados", problem.Label);
        Assert.Equal(FormOfferErrors.TooFewOptionsCode, problem.Code);
        Assert.Equal(3, problem.MinSelections);
        Assert.Equal(FormOfferErrors.TooFewOptions, result.FirstError());
        Assert.Equal(2, Assert.Single(result.OptionCounts).Count);
    }

    [Fact]
    public async Task Empty_filtered_catalog_reports_no_options_when_required_and_succeeds_empty_when_optional()
    {
        var catalogId = Guid.NewGuid();
        var harness = new OfferTestHarness();
        harness.AddMembersCatalog(catalogId, "Supervisores", new CatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: false, null, null, null));

        var requiredId = Guid.NewGuid();
        var optionalId = Guid.NewGuid();
        var optionalMultiId = Guid.NewGuid();
        var version = Version(
            CatalogChoice(requiredId, "Supervisor obligatorio", catalogId, required: true),
            CatalogChoice(optionalId, "Supervisor opcional", catalogId, required: false),
            CatalogMultiChoice(optionalMultiId, "Acompañantes opcionales", catalogId, min: 0, max: 3));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        var problem = Assert.Single(result.Problems);
        Assert.Equal(requiredId, problem.FieldId);
        Assert.Equal(FormOfferErrors.NoOptionsCode, problem.Code);
        Assert.Equal(FormOfferErrors.NoOptions, result.FirstError());
        Assert.Empty(result.Offers[optionalId]);
        Assert.Empty(result.Offers[optionalMultiId]);
    }

    [Fact]
    public async Task Inactive_missing_or_unusable_catalogs_report_catalog_unavailable()
    {
        var inactiveId = Guid.NewGuid();
        var emptyManualId = Guid.NewGuid();
        var contactsNoChannelId = Guid.NewGuid();
        var missingId = Guid.NewGuid();

        var harness = new OfferTestHarness { ContactsChannelAvailable = false };
        harness.AddManualCatalog(inactiveId, "Dado de baja", totalActive: 3, isActive: false);
        harness.AddManualCatalog(emptyManualId, "Sin activas", totalActive: 0, isActive: true);
        harness.AddContactsCatalog(contactsNoChannelId, "Clientes VIP", new CatalogFilters(
            ContactsCatalogSource.Version, [], ExcludeRecipient: false, null, null, null));

        var f1 = Guid.NewGuid();
        var f2 = Guid.NewGuid();
        var f3 = Guid.NewGuid();
        var f4 = Guid.NewGuid();
        var version = Version(
            CatalogChoice(f1, "P1", inactiveId, required: false),
            CatalogChoice(f2, "P2", emptyManualId, required: false),
            CatalogChoice(f3, "P3", contactsNoChannelId, required: true),
            CatalogChoice(f4, "P4", missingId, required: true));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        Assert.Equal([f1, f2, f3, f4], result.Problems.Select(problem => problem.FieldId!.Value));
        Assert.All(result.Problems, problem => Assert.Equal(FormOfferErrors.CatalogUnavailableCode, problem.Code));
        Assert.Equal(FormOfferErrors.CatalogUnavailable, result.FirstError());
    }

    [Fact]
    public async Task Invalid_option_presentation_in_catalog_or_question_reports_presentation_invalid()
    {
        var catalogA = Guid.NewGuid();
        var catalogB = Guid.NewGuid();
        var zoneField = new FormCatalogField(Guid.NewGuid(), "zona", "Zona", FormCatalogFieldType.Text, null, false, false, null, null, null, 0, true);

        var harness = new OfferTestHarness();
        // Catálogo A: la presentación del propio catálogo usa «zona», que está vacía en la opción activa -> TitleEmpty.
        harness.AddManualCatalog(
            catalogA,
            "Proveedores A",
            [new FormCatalogStoredItemRow(Guid.NewGuid(), "P1", "P1", "Acme", null, null, 0, true, "{}")],
            fields: [zoneField],
            presentation: new FormCatalogPresentation([FormCatalogPresentation.Field(zoneField.Id)], [FormCatalogPresentation.Text]));

        // Catálogo B: presentación válida en el catálogo, pero la presentación propia de la pregunta supera 30 caracteres en el título.
        harness.AddManualCatalog(
            catalogB,
            "Proveedores B",
            [new FormCatalogStoredItemRow(Guid.NewGuid(), "CODIGO-LARGO", "CODIGO-LARGO", "Distribuidora del Sur Argentino", "Detalle", null, 0, true, "{}")]);

        var qA = Guid.NewGuid();
        var qB = Guid.NewGuid();
        var version = Version(
            CatalogChoice(qA, "Proveedor A", catalogA, required: true),
            CatalogChoice(qB, "Proveedor B", catalogB, required: true,
                presentation: new StructuredOptionPresentation([FormCatalogPresentation.Text, FormCatalogPresentation.Code], [])));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        Assert.Equal([qA, qB], result.Problems.Select(problem => problem.FieldId!.Value));
        Assert.All(result.Problems, problem => Assert.Equal(FormOfferErrors.PresentationInvalidCode, problem.Code));
        Assert.Equal(FormOfferErrors.PresentationInvalid, result.FirstError());
    }

    [Fact]
    public async Task Members_and_contacts_cut_long_names_with_form_option_title_and_exclude_recipient()
    {
        var membersCatalogId = Guid.NewGuid();
        var contactsCatalogId = Guid.NewGuid();
        var recipientUserId = Guid.NewGuid();
        var recipientMemberId = Guid.NewGuid();
        var otherMemberId = Guid.NewGuid();
        var contact1Id = Guid.NewGuid();
        var contact2Id = Guid.NewGuid();
        const string longMemberName = "María de los Ángeles Fernández Ruiz";
        const string longContactName = "Comercializadora Agropecuaria Pampeana S.A.";

        var harness = new OfferTestHarness();
        harness.MemberByUser[recipientUserId] = recipientMemberId;
        harness.Members =
        [
            new MemberDirectoryRow(recipientMemberId, "Quien recibe", ["Ventas"]),
            new MemberDirectoryRow(otherMemberId, longMemberName, ["Logística", "Norte"]),
        ];
        harness.Contacts =
        [
            new StructuredContact(contact1Id, longContactName, ["Mayorista"]),
            new StructuredContact(contact2Id, "Ana Paz", []),
        ];

        harness.AddMembersCatalog(membersCatalogId, "Compañeros", new CatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: true, MembersCatalogSource.Company, null, null));
        harness.AddContactsCatalog(contactsCatalogId, "Clientes", new CatalogFilters(
            ContactsCatalogSource.Version, [], ExcludeRecipient: true, ContactsCatalogSource.Tags, null, null));

        var qMembers = Guid.NewGuid();
        var qContacts = Guid.NewGuid();
        var version = Version(
            CatalogChoice(qMembers, "Compañero", membersCatalogId, required: true),
            CatalogMultiChoice(qContacts, "Clientes visitados", contactsCatalogId, min: 1, max: 5));

        var forMember = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(recipientUserId), "es-AR", Ct);
        Assert.True(forMember.CanSend);

        var offeredMember = Assert.Single(forMember.Offers[qMembers]);
        Assert.Equal(new StructuredCatalogItemRef(membersCatalogId, otherMemberId), offeredMember.ItemRef);
        Assert.Equal(30, offeredMember.Text.Length);
        Assert.EndsWith(FormOptionTitle.Ellipsis, offeredMember.Text, StringComparison.Ordinal);
        Assert.Equal(longMemberName + " · Logística, Norte", offeredMember.Detail);
        Assert.Null(offeredMember.Code);
        Assert.Null(offeredMember.Value);

        var forContact = await harness.Builder.BuildAsync(version, StructuredRecipient.Contact(contact1Id), "es-AR", Ct);
        Assert.True(forContact.CanSend);
        var offeredContact = Assert.Single(forContact.Offers[qContacts]);
        Assert.Equal(new StructuredCatalogItemRef(contactsCatalogId, contact2Id), offeredContact.ItemRef);
        Assert.Equal("Ana Paz", offeredContact.Text);
        Assert.Null(offeredContact.Detail);
    }

    [Fact]
    public async Task Manual_offer_requests_only_referenced_field_keys_and_seals_code_and_typed_value()
    {
        var catalogId = Guid.NewGuid();
        var usedField = new FormCatalogField(Guid.NewGuid(), "marca", "Marca", FormCatalogFieldType.Text, null, false, false, null, null, null, 0, true);
        var unusedField = new FormCatalogField(Guid.NewGuid(), "interno", "Interno", FormCatalogFieldType.Text, null, false, false, null, null, null, 1, true);
        var itemId = Guid.NewGuid();

        var harness = new OfferTestHarness();
        harness.AddManualCatalog(
            catalogId,
            "Insumos",
            [
                new FormCatalogStoredItemRow(
                    itemId,
                    "INS-01",
                    "INS-01",
                    "Fertilizante",
                    "Bolsa 50 kg",
                    "1250.5",
                    0,
                    true,
                    JsonSerializer.Serialize(new Dictionary<string, string> { ["marca"] = "AgroSur", ["interno"] = "Secreto" })),
            ],
            valueType: FormCatalogValueType.DecimalNumber,
            fields: [usedField, unusedField]);

        var fieldId = Guid.NewGuid();
        var version = Version(CatalogChoice(
            fieldId,
            "Insumo",
            catalogId,
            required: true,
            presentation: new StructuredOptionPresentation(
                [FormCatalogPresentation.Text],
                [FormCatalogPresentation.Field(usedField.Id), FormCatalogPresentation.Value])));

        var result = await harness.Builder.BuildAsync(version, StructuredRecipient.Member(Guid.NewGuid()), "es-AR", Ct);

        Assert.True(result.CanSend);
        var option = Assert.Single(result.Offers[fieldId]);
        Assert.Equal(new StructuredCatalogItemRef(catalogId, itemId), option.ItemRef);
        Assert.Equal("Fertilizante", option.Text);
        Assert.Equal("AgroSur · 1.250,5", option.Detail);
        Assert.Equal("INS-01", option.Code);
        Assert.Equal("1250.5", option.Value);
        Assert.Equal(["marca"], Assert.Single(harness.CatalogReader.RequestedFieldKeys));
    }

    [Fact]
    public async Task Preview_samples_take_first_20_active_options_and_viewer_recipient_view_and_none_without_formcatalogs_read()
    {
        var manualCatalogId = Guid.NewGuid();
        var membersCatalogId = Guid.NewGuid();
        var contactsCatalogId = Guid.NewGuid();
        var viewerUserId = Guid.NewGuid();
        var viewerMemberId = Guid.NewGuid();

        var harness = new OfferTestHarness();
        harness.AddManualCatalog(manualCatalogId, "Repuestos", totalActive: 50);
        harness.MemberByUser[viewerUserId] = viewerMemberId;
        harness.Members.Add(new MemberDirectoryRow(viewerMemberId, "Laura Ríos", ["Norte"]));
        for (var i = 1; i <= 25; i++)
        {
            harness.Members.Add(new MemberDirectoryRow(Guid.NewGuid(), $"Técnico {i:00}", ["Norte"]));
            harness.Contacts.Add(new StructuredContact(Guid.NewGuid(), $"Cliente {i:00}", ["VIP"]));
        }

        harness.AddMembersCatalog(membersCatalogId, "Técnicos", new CatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: true, MembersCatalogSource.Company, null, viewerMemberId));
        harness.AddContactsCatalog(contactsCatalogId, "Clientes", new CatalogFilters(
            ContactsCatalogSource.Version, [], ExcludeRecipient: false, ContactsCatalogSource.Tags, null, null));

        var qManual = Guid.NewGuid();
        var qMembers = Guid.NewGuid();
        var qContacts = Guid.NewGuid();
        var version = Version(
            CatalogChoice(qManual, "Repuesto", manualCatalogId, required: true),
            CatalogChoice(qMembers, "Técnico", membersCatalogId, required: true),
            CatalogChoice(qContacts, "Cliente", contactsCatalogId, required: false));

        // 1. Sin formcatalogs.read -> ninguna opción de ejemplo ni lecturas de catálogo.
        var withoutPermission = await harness.Builder.BuildPreviewSamplesAsync(version, viewerUserId, FormPreviewSampleAccess.None, "es-AR", Ct);
        Assert.Empty(withoutPermission);
        Assert.Empty(harness.CatalogReader.BatchTakes);

        // 2. Con formcatalogs.read -> primeras 20 activas en orden, y en miembros/contactos la lista que vería quien mira.
        var withPermission = await harness.Builder.BuildPreviewSamplesAsync(version, viewerUserId, FormPreviewSampleAccess.Everything, "es-AR", Ct);
        Assert.Equal([(manualCatalogId, 20)], harness.CatalogReader.BatchTakes);
        Assert.Equal(20, withPermission[qManual].Count);
        Assert.Equal("Opción 1", withPermission[qManual][0].Text);
        Assert.Equal("Opción 20", withPermission[qManual][19].Text);

        Assert.Equal(20, withPermission[qMembers].Count);
        Assert.DoesNotContain(withPermission[qMembers], option => option.Text == "Laura Ríos");
        Assert.Equal("Técnico 01", withPermission[qMembers][0].Text);
        Assert.Equal("Norte", withPermission[qMembers][0].Detail);

        Assert.Equal(20, withPermission[qContacts].Count);
        Assert.Equal("Cliente 01", withPermission[qContacts][0].Text);
        Assert.Equal("VIP", withPermission[qContacts][0].Detail);
    }

    [Fact]
    public async Task Each_zone_gets_only_its_options_filtered_before_the_limit_for_the_real_member()
    {
        var zones = new ZoneScenario();
        var question = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, zones.ZoneData.Id, null),
            new StructuredOptionFilter(zones.KindField.Id, null, "Frío"));

        var north = await zones.Harness.Builder.BuildAsync(Version(question), StructuredRecipient.Member(zones.NorthUser), "es-AR", Ct);
        var south = await zones.Harness.Builder.BuildAsync(Version(question), StructuredRecipient.Member(zones.SouthUser), "es-AR", Ct);

        Assert.True(north.CanSend);
        Assert.Equal(["Frigorífico Norte"], north.Offers[question.FieldId].Select(option => option.Text));
        Assert.Equal(["Frigorífico Sur", "Lácteos Sur"], south.Offers[question.FieldId].Select(option => option.Text));
        // Se filtra en la base, antes del tope, con una fila más: nunca la lista entera ni el lote sin filtro.
        Assert.Empty(zones.Harness.CatalogReader.BatchTakes);
        Assert.All(zones.Harness.CatalogReader.MatchingTakes, read => Assert.Equal((zones.ProvidersId, FormLimits.MaxCatalogChoiceOptions + 1),
            (read.CatalogId, read.Take)));
        Assert.Equal([zones.NorthUser, zones.SouthUser], zones.Harness.PersonDataReads);
    }

    [Fact]
    public async Task Without_the_data_or_with_an_option_of_another_source_the_operator_sees_the_reason_and_the_count_but_no_options()
    {
        var zones = new ZoneScenario();
        var question = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, zones.ZoneData.Id, null));
        var withoutData = Guid.NewGuid();
        var otherSource = Guid.NewGuid();
        zones.Harness.ValuesByUser[otherSource] = new() { [zones.ZoneData.Id] = Guid.NewGuid().ToString("D") };
        var retired = Guid.NewGuid();
        zones.Harness.ValuesByUser[retired] = new() { [zones.ZoneData.Id] = zones.RetiredZone.ToString("D") };

        foreach (var user in new[] { withoutData, otherSource })
        {
            var result = await zones.Harness.Builder.BuildAsync(Version(question), StructuredRecipient.Member(user), "es-AR", Ct);
            var problem = Assert.Single(result.Problems);
            Assert.Equal(FormOfferErrors.RecipientDataMissingCode, problem.Code);
            Assert.Equal("Zona", problem.DataName);
            Assert.Null(problem.MaxOptions);
            Assert.Equal((question.FieldId, 0), (Assert.Single(result.OptionCounts).FieldId, result.OptionCounts[0].Count));
            Assert.Empty(result.Offers[question.FieldId]);
            var error = result.FirstError()!;
            Assert.Equal((FormOfferErrors.RecipientDataMissingCode, (object?)"Zona"), (error.Code, error.Metadata![FormOfferErrors.DataNameKey]));
        }

        Assert.Empty(zones.Harness.CatalogReader.MatchingTakes);

        // Una opción dada de baja de la fuente actual se conserva y sigue filtrando.
        var kept = await zones.Harness.Builder.BuildAsync(Version(question), StructuredRecipient.Member(retired), "es-AR", Ct);
        Assert.Equal(["Depósito Este"], kept.Offers[question.FieldId].Select(option => option.Text));
    }

    [Fact]
    public async Task A_broken_filter_stops_the_offer_and_never_sends_the_whole_list()
    {
        var zones = new ZoneScenario();
        var dataField = zones.KindField with { Id = Guid.NewGuid(), Key = "nota", Role = FormCatalogFieldRole.Data };
        var removedField = zones.KindField with { Id = Guid.NewGuid(), Key = "viejo", IsActive = false };
        var otherSourceData = new FormPersonDataActiveRow(Guid.NewGuid(), "Región", FormPersonDataType.Catalog, Guid.NewGuid(), "region");
        var textData = new FormPersonDataActiveRow(Guid.NewGuid(), "Legajo", FormPersonDataType.Text, null, "legajo");
        zones.Harness.PersonData.AddRange([otherSourceData, textData]);
        zones.SetFields(zones.ZoneField, zones.KindField, zones.OwnField, dataField, removedField);

        StructuredOptionFilter[] broken =
        [
            new(Guid.NewGuid(), null, "Frío"),                         // un campo que ya no está
            new(dataField.Id, null, "Frío"),                           // un campo que dejó de ser «Filtro»
            new(removedField.Id, null, "Frío"),                        // un campo quitado
            new(zones.ZoneField.Id, Guid.NewGuid(), null),             // un dato dado de baja
            new(zones.ZoneField.Id, otherSourceData.Id, null),         // un dato con otra fuente
            new(zones.ZoneField.Id, textData.Id, null),                // un dato de texto
            new(zones.KindField.Id, zones.ZoneData.Id, null),          // según quien lo recibe en un campo que no es de catálogo
            new(zones.OwnField.Id, null, "quizás"),                    // un valor fijo que no es de su tipo
            new(zones.ZoneField.Id, null, "no-es-una-opción"),
        ];
        foreach (var filter in broken)
        {
            var question = zones.Question(filter);
            var result = await zones.Harness.Builder.BuildAsync(Version(question), StructuredRecipient.Member(zones.NorthUser), "es-AR", Ct);
            Assert.Equal(FormOfferErrors.FilterUnavailableCode, Assert.Single(result.Problems).Code);
            Assert.Empty(result.Offers[question.FieldId]);
        }

        Assert.Empty(zones.Harness.CatalogReader.BatchTakes);
        Assert.Empty(zones.Harness.CatalogReader.MatchingTakes);
    }

    [Fact]
    public async Task A_customer_gets_the_fixed_filters_but_not_a_question_that_depends_on_a_persons_data()
    {
        var zones = new ZoneScenario();
        var customer = StructuredRecipient.Contact(Guid.NewGuid());
        var fixedOnly = zones.Question(new StructuredOptionFilter(zones.KindField.Id, null, "Frío"),
            new StructuredOptionFilter(zones.OwnField.Id, null, "true"));
        var byRecipient = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, zones.ZoneData.Id, null));

        var offered = await zones.Harness.Builder.BuildAsync(Version(fixedOnly), customer, "es-AR", Ct);
        var refused = await zones.Harness.Builder.BuildAsync(Version(byRecipient), customer, "es-AR", Ct);

        Assert.Equal(["Frigorífico Norte", "Frigorífico Sur"], offered.Offers[fixedOnly.FieldId].Select(option => option.Text));
        Assert.Equal(FormOfferErrors.NotForCustomersCode, Assert.Single(refused.Problems).Code);
        Assert.Equal(FormOfferErrors.NotForCustomers, refused.FirstError());
        Assert.Empty(zones.Harness.PersonDataReads);
    }

    [Fact]
    public async Task Filtered_options_over_the_limit_report_too_many_with_the_read_count_and_two_hundred_are_offered()
    {
        var zones = new ZoneScenario();
        zones.SetNorthOptions(FormLimits.MaxCatalogChoiceOptions);
        var choice = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, zones.ZoneData.Id, null));

        var exact = await zones.Harness.Builder.BuildAsync(Version(choice), StructuredRecipient.Member(zones.NorthUser), "es-AR", Ct);
        Assert.Equal(FormLimits.MaxCatalogChoiceOptions, exact.Offers[choice.FieldId].Count);

        zones.SetNorthOptions(FormLimits.MaxCatalogChoiceOptions + 1);
        var over = await zones.Harness.Builder.BuildAsync(Version(choice), StructuredRecipient.Member(zones.NorthUser), "es-AR", Ct);
        var problem = Assert.Single(over.Problems);
        Assert.Equal((FormOfferErrors.TooManyOptionsCode, (int?)FormLimits.MaxCatalogChoiceOptions), (problem.Code, problem.MaxOptions));
        Assert.Equal(FormLimits.MaxCatalogChoiceOptions + 1, Assert.Single(over.OptionCounts).Count);
        Assert.Empty(over.Offers[choice.FieldId]);
    }

    [Fact]
    public async Task The_official_preview_uses_the_fixed_filters_and_not_the_ones_by_recipient()
    {
        var zones = new ZoneScenario();
        var both = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, zones.ZoneData.Id, null),
            new StructuredOptionFilter(zones.KindField.Id, null, "Frío"));
        var byRecipientOnly = zones.Question(new StructuredOptionFilter(zones.ZoneField.Id, Guid.NewGuid(), null));
        var brokenFixed = zones.Question(new StructuredOptionFilter(Guid.NewGuid(), null, "Frío"));

        var samples = await zones.Harness.Builder.BuildPreviewSamplesAsync(Version(both, byRecipientOnly, brokenFixed), Guid.NewGuid(),
            FormPreviewSampleAccess.Everything, "es-AR", Ct);

        Assert.Equal(["Frigorífico Norte", "Frigorífico Sur", "Lácteos Sur"], samples[both.FieldId].Select(sample => sample.Text));
        Assert.Equal(5, samples[byRecipientOnly.FieldId].Count);
        Assert.Empty(samples[brokenFixed.FieldId]);
        Assert.Empty(zones.Harness.PersonDataReads);
        Assert.All(zones.Harness.CatalogReader.MatchingTakes, read => Assert.Equal(FormOfferBuilder.PreviewSampleLimit, read.Take));
    }

    /// <summary>
    /// Proveedores con su zona (un campo «De un catálogo» de Zonas), su rubro y si es propio, todos «Filtro»; el dato «Zona» de las
    /// personas toma sus opciones de Zonas, y hay una persona del norte y una del sur.
    /// </summary>
    private sealed class ZoneScenario
    {
        public OfferTestHarness Harness { get; } = new();
        public Guid ZonesId { get; } = Guid.NewGuid();
        public Guid ProvidersId { get; } = Guid.NewGuid();
        public Guid North { get; } = Guid.NewGuid();
        public Guid South { get; } = Guid.NewGuid();
        public Guid RetiredZone { get; } = Guid.NewGuid();
        public Guid NorthUser { get; } = Guid.NewGuid();
        public Guid SouthUser { get; } = Guid.NewGuid();
        public FormCatalogField ZoneField { get; }
        public FormCatalogField KindField { get; } = FilterField("rubro", "Rubro", FormCatalogFieldType.Text, null, 1);
        public FormCatalogField OwnField { get; } = FilterField("propio", "Propio", FormCatalogFieldType.YesNo, null, 2);
        public FormPersonDataActiveRow ZoneData { get; }

        public ZoneScenario()
        {
            ZoneField = FilterField("zona", "Zona", FormCatalogFieldType.Catalog, ZonesId, 0);
            ZoneData = new FormPersonDataActiveRow(Guid.NewGuid(), "Zona", FormPersonDataType.Catalog, ZonesId, "zona");
            Harness.AddManualCatalog(ZonesId, "Zonas",
            [
                new FormCatalogStoredItemRow(North, "N", "N", "Norte", null, null, 0, true),
                new FormCatalogStoredItemRow(South, "S", "S", "Sur", null, null, 1, true),
                new FormCatalogStoredItemRow(RetiredZone, "E", "E", "Este", null, null, 2, false),
            ]);
            Harness.AddManualCatalog(ProvidersId, "Proveedores",
            [
                Provider(0, "Frigorífico Norte", North, "Frío", true),
                Provider(1, "Ferretería Norte", North, "Seco", false),
                Provider(2, "Frigorífico Sur", South, "Frío", true),
                Provider(3, "Lácteos Sur", South, "Frío", false),
                Provider(4, "Depósito Este", RetiredZone, "Seco", false),
            ], fields: [ZoneField, KindField, OwnField]);
            Harness.PersonData.Add(ZoneData);
            Harness.ValuesByUser[NorthUser] = new() { [ZoneData.Id] = North.ToString("D") };
            Harness.ValuesByUser[SouthUser] = new() { [ZoneData.Id] = South.ToString("D") };
        }

        public StructuredFormQuestion Question(params StructuredOptionFilter[] filters) =>
            CatalogChoice(Guid.NewGuid(), "Proveedor", ProvidersId, required: true) with { Filters = filters };

        public void SetFields(params FormCatalogField[] fields) =>
            Harness.CatalogReader.Presentations[ProvidersId] = new FormCatalogPresentationRow(FormCatalogField.ToJson(fields),
                FormCatalogPresentation.Default.ToJson());

        /// <summary>Deja exactamente <paramref name="count"/> proveedores del norte, todos «Frío», detrás de los demás.</summary>
        public void SetNorthOptions(int count)
        {
            var items = Harness.CatalogReader.Items[ProvidersId];
            items.RemoveAll(item => item.FieldValuesJson.Contains(North.ToString("D"), StringComparison.Ordinal));
            var start = items.Max(item => item.Position) + 1;
            items.AddRange(Enumerable.Range(0, count).Select(index => Provider(start + index, $"Norte {index + 1:000}", North, "Frío", true)));
        }

        private static FormCatalogField FilterField(string key, string name, FormCatalogFieldType type, Guid? source, int position) =>
            new(Guid.NewGuid(), key, name, type, source, false, false, null, null, null, position, true, FormCatalogFieldRole.Filter);

        private static FormCatalogStoredItemRow Provider(int position, string text, Guid zone, string kind, bool own) =>
            new(Guid.NewGuid(), $"P{position}", $"P{position}", text, null, null, position, true,
                $$"""{"zona": "{{zone:D}}", "rubro": "{{kind}}", "propio": {{(own ? "true" : "false")}}}""");
    }

    private static StructuredFormVersion Version(params StructuredFormQuestion[] questions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "VIS", "Visita", StructuredFormAudience.Both, "Enviar", questions, [], new string('a', 64));

    private static StructuredFormQuestion CatalogChoice(Guid fieldId, string label, Guid catalogId, bool required,
        StructuredOptionPresentation? presentation = null) =>
        new(fieldId, StructuredQuestionType.Choice, label, null, required, null, null, null, null, catalogId, presentation, []);

    private static StructuredFormQuestion CatalogMultiChoice(Guid fieldId, string label, Guid catalogId, int min, int max,
        StructuredOptionPresentation? presentation = null) =>
        new(fieldId, StructuredQuestionType.MultiChoice, label, null, min > 0, null, null, min, max, catalogId, presentation, []);

    internal sealed class OfferTestHarness
    {
        public FakeCatalogReader CatalogReader { get; } = new();
        public Dictionary<Guid, Guid> MemberByUser { get; } = [];
        public List<MemberDirectoryRow> Members { get; set; } = [];
        public List<StructuredContact> Contacts { get; set; } = [];
        public bool ContactsChannelAvailable { get; set; } = true;

        /// <summary>Los datos activos de las personas y los valores del miembro real de cada cuenta (E16).</summary>
        public List<FormPersonDataActiveRow> PersonData { get; } = [];
        public Dictionary<Guid, Dictionary<Guid, string>> ValuesByUser { get; } = [];

        public FormOfferBuilder Builder
        {
            get
            {
                var referenceCatalog = new JsonReferenceDataCatalog();
                var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc));
                var formatter = new DisplayFormatter(referenceCatalog, referenceCatalog, referenceCatalog, referenceCatalog,
                    referenceCatalog, new LibPhoneNumberDisplayFormatter(), new TimeZoneService(clock), clock);
                var values = new FormCatalogFieldValuePolicy(formatter);
                var presentations = new FormCatalogPresentationBuilder(CatalogReader, values);
                var directory = new FakeMemberDirectory(this);
                var contactSource = new FakeContactSource(this);
                var filtersPolicy = new FormCatalogFiltersPolicy(directory, contactSource, new NoPermissions(), new NoCurrentUser());
                var personData = InterfaceStub.Of<IFormPersonDataReader>(new()
                {
                    [nameof(IFormPersonDataReader.ListActiveAsync)] = _ =>
                        Task.FromResult<IReadOnlyList<FormPersonDataActiveRow>>([.. PersonData]),
                    [nameof(IFormPersonDataReader.ListRecipientValuesAsync)] = args =>
                    {
                        PersonDataReads.Add((Guid)args[0]!);
                        return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                            ValuesByUser.GetValueOrDefault((Guid)args[0]!) ?? new Dictionary<Guid, string>());
                    },
                });
                return new FormOfferBuilder(CatalogReader, presentations, filtersPolicy, values, directory, contactSource,
                    new FormOfferFilterResolver(CatalogReader, personData));
            }
        }

        /// <summary>Las cuentas de las que se leyeron los valores del miembro real.</summary>
        public List<Guid> PersonDataReads { get; } = [];

        public void AddManualCatalog(Guid id, string name, int totalActive, bool isActive = true)
        {
            var items = Enumerable.Range(0, totalActive)
                .Select(i => new FormCatalogStoredItemRow(Guid.NewGuid(), $"C{i + 1}", $"C{i + 1}", $"Opción {i + 1}", null, null, i, true, "{}"))
                .ToArray();
            AddManualCatalog(id, name, items, isActive: isActive);
        }

        public void AddManualCatalog(Guid id, string name, FormCatalogStoredItemRow[] items,
            FormCatalogValueType valueType = FormCatalogValueType.Text, bool isActive = true,
            FormCatalogField[]? fields = null, FormCatalogPresentation? presentation = null)
        {
            var activeCount = items.Count(item => item.IsActive);
            CatalogReader.Catalogs[id] = new FormCatalogStoredRow(id, name, null, FormCatalogSource.Manual, valueType, null,
                isActive, items.Length, activeCount, NowUtc, null, 1);
            CatalogReader.Items[id] = [.. items];
            CatalogReader.Presentations[id] = new FormCatalogPresentationRow(
                FormCatalogField.ToJson(fields ?? []),
                (presentation ?? FormCatalogPresentation.Default).ToJson());
        }

        public void AddMembersCatalog(Guid id, string name, CatalogFilters filters, bool isActive = true) =>
            CatalogReader.Catalogs[id] = new FormCatalogStoredRow(id, name, null, FormCatalogSource.Members, FormCatalogValueType.Text,
                filters, isActive, 0, 0, NowUtc, null, 1);

        public void AddContactsCatalog(Guid id, string name, CatalogFilters filters, bool isActive = true) =>
            CatalogReader.Catalogs[id] = new FormCatalogStoredRow(id, name, null, FormCatalogSource.Contacts, FormCatalogValueType.Text,
                filters, isActive, 0, 0, NowUtc, null, 1);
    }

    internal sealed class FakeCatalogReader : IFormCatalogReader
    {
        public Dictionary<Guid, FormCatalogStoredRow> Catalogs { get; } = [];
        public Dictionary<Guid, List<FormCatalogStoredItemRow>> Items { get; } = [];
        public Dictionary<Guid, FormCatalogPresentationRow> Presentations { get; } = [];
        public List<(Guid CatalogId, int Take)> BatchTakes { get; } = [];
        public List<string[]> RequestedFieldKeys { get; } = [];

        /// <summary>Los lotes filtrados en la base (E16): el catálogo, el objeto que tienen que contener sus campos y el tope.</summary>
        public List<(Guid CatalogId, string Match, int Take)> MatchingTakes { get; } = [];

        public Task<IReadOnlyList<FormCorrectionCatalogOptionRow>> ListCorrectionOptionsAsync(Guid[] catalogIds, Guid[] optionIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionTextRow>> ListOptionTextsByIdsAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogRow>> ListEntryCatalogsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogOptionsRow>> SummarizeEntryCatalogsAsync(
            IReadOnlyCollection<FormEntryCatalogOptionsQuery> queries, CancellationToken ct) => throw new NotSupportedException();

        public Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult(Catalogs.GetValueOrDefault(catalogId));

        public Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult(Presentations.GetValueOrDefault(catalogId));

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId,
            IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take, CancellationToken ct)
        {
            BatchTakes.Add((catalogId, take));
            return Task.FromResult(ActiveBatch(Items.GetValueOrDefault(catalogId) ?? [], fieldKeys, afterPosition, take));
        }

        // Como FieldValuesJson @> match: cada clave del filtro está en los campos de la opción con el mismo valor JSON.
        public Task<PagedResult<FormCatalogStoredItemRow>> ListEntryOptionsAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
            string? match, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListMatchingActiveItemBatchAsync(Guid catalogId,
            IReadOnlyCollection<string> fieldKeys, string match, int take, CancellationToken ct)
        {
            MatchingTakes.Add((catalogId, match, take));
            var wanted = FormCatalogItem.FieldValuesFromJson(match);
            var matching = (Items.GetValueOrDefault(catalogId) ?? []).Where(item =>
            {
                var stored = FormCatalogItem.FieldValuesFromJson(item.FieldValuesJson);
                return wanted.All(pair => stored.TryGetValue(pair.Key, out var value) && FormCatalogFieldValues.SameValue(value, pair.Value));
            });
            return Task.FromResult(ActiveBatch(matching, fieldKeys, afterPosition: null, take));
        }

        private IReadOnlyList<FormCatalogStoredItemRow> ActiveBatch(IEnumerable<FormCatalogStoredItemRow> items,
            IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take)
        {
            string[] keys = [.. fieldKeys];
            RequestedFieldKeys.Add(keys);
            var keySet = keys.ToHashSet(StringComparer.Ordinal);
            return [.. items
                .Where(item => item.IsActive && (afterPosition is null || item.Position > afterPosition))
                .OrderBy(item => item.Position).Take(take)
                .Select(item => keySet.Count == 0
                    ? item with { FieldValuesJson = "{}" }
                    : item with
                    {
                        FieldValuesJson = JsonSerializer.Serialize(FormCatalogItem.FieldValuesFromJson(item.FieldValuesJson)
                            .Where(entry => keySet.Contains(entry.Key))
                            .ToDictionary(entry => entry.Key, entry => entry.Value)),
                    })];
        }

        // Las opciones de la fuente con esas identidades, activas y dadas de baja.
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalogOptionRow>>([.. (Items.GetValueOrDefault(catalogId) ?? [])
                .Where(item => optionIds.Contains(item.Id))
                .Select(item => new FormCatalogOptionRow(item.Id, item.Code, item.CodeNormalized, item.Text, item.Position, item.IsActive))]);
        public Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogLogicRow>> ListLogicReferencesAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId, IReadOnlyCollection<string> normalizedTexts, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId, IReadOnlyCollection<string> searches, int perSearch, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeMemberDirectory(OfferTestHarness harness) : IMemberDirectoryReader
    {
        public Task<MemberDirectoryResponse> ListAsync(MemberDirectoryQuery query, CancellationToken ct)
        {
            var excludedMember = query.ExcludedMemberId
                ?? (query.ExcludedUserId is { } userId && harness.MemberByUser.TryGetValue(userId, out var mapped) ? mapped : null);
            var filtered = harness.Members
                .Where(row => excludedMember is null || row.MemberId != excludedMember)
                .ToList();
            var exceeds = filtered.Count > query.Limit;
            return Task.FromResult(new MemberDirectoryResponse([.. filtered.Take(query.Limit)], filtered.Count, exceeds));
        }

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListRolesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([]);
        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([]);
        public Task<MemberDirectorySampleRow?> FindSampleAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectorySampleRow>> ListSamplesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectoryNameRow>> ListRolesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<MemberDirectoryNameRow>> ListCompaniesAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesMatchingAsync(string search, IReadOnlyCollection<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MemberDirectoryAccountRow>> ListAccountsMatchingAsync(string search, IReadOnlyCollection<Guid> userIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeContactSource(OfferTestHarness harness) : IStructuredContactSource
    {
        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(harness.ContactsChannelAvailable);
        public Task<bool> IsRestrictedForCurrentUserAsync(CancellationToken ct) => Task.FromResult(false);

        public Task<StructuredContactPage> ListAsync(StructuredContactQuery query, CancellationToken ct)
        {
            var filtered = harness.Contacts
                .Where(contact => query.ExcludedContactId is null || contact.Id != query.ExcludedContactId)
                .ToList();
            var exceeds = filtered.Count > query.Limit;
            return Task.FromResult(new StructuredContactPage([.. filtered.Take(query.Limit)], filtered.Count, exceeds));
        }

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
        public Domain.Users.Access? Access => null;
    }
}
