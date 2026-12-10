using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E14 (B9, §6.7, §6b.3 y §10): aislamiento entre organizaciones y RLS de respuestas, captura idempotente y correlativa sin saltos bajo
/// concurrencia, empresas activas de quien responde (decisión 9), rechazo de opción dada de baja sin consumir número y sellado por lote
/// de campos y del texto de opciones fuente («De un catálogo»).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormRecordIsolationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Capture_is_idempotent_issues_contiguous_numbers_under_concurrency_and_seals_respondent_companies()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Captura concurrente");
        using var _ = client;

        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Estancia Norte", Ct);
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(
            client,
            tenantId,
            ownerId,
            "Parte de aplicación",
            "APL",
            FormAudience.Both,
            [
                new
                {
                    type = "ShortText",
                    label = "Lote",
                    required = true,
                    maxLength = 80,
                },
                new
                {
                    type = "MultiChoice",
                    label = "Tareas",
                    required = true,
                    minSelections = 1,
                    maxSelections = 3,
                    options = new object[]
                    {
                        new { label = "Siembra" },
                        new { label = "Pulverización" },
                        new { label = "Cosecha" },
                    },
                },
            ]);

        var loteFieldId = questions[0].GetProperty("fieldId").GetGuid();
        var tareasField = questions[1];
        var tareasFieldId = tareasField.GetProperty("fieldId").GetGuid();
        var opts = tareasField.GetProperty("options").EnumerateArray().ToArray();
        var choiceA = new StructuredChosenOption(opts[0].GetProperty("choiceId").GetGuid(), opts[0].GetProperty("label").GetString()!);
        var choiceC = new StructuredChosenOption(opts[2].GetProperty("choiceId").GetGuid(), opts[2].GetProperty("label").GetString()!);

        var submittedAtUtc = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
        var sourceKey1 = $"whatsapp:{Guid.CreateVersion7():D}";
        var sourceKey2 = $"whatsapp:{Guid.CreateVersion7():D}";

        // Dos capturas simultáneas sobre el mismo formulario emiten 1 y 2 sin saltos ni choque de xmin con el borrador.
        var capture1 = new StructuredRecordCapture(
            sourceKey1,
            formId,
            versionId,
            StructuredRecipient.Member(ownerId),
            submittedAtUtc,
            [
                new StructuredCapturedValue(loteFieldId, Text: "Lote 14"),
                // Orden deliberadamente C luego A: debe conservarse tal cual llegó.
                new StructuredCapturedValue(tareasFieldId, Choices: [choiceC, choiceA]),
            ],
            "es-AR");
        var capture2 = new StructuredRecordCapture(
            sourceKey2,
            formId,
            versionId,
            StructuredRecipient.Member(ownerId),
            submittedAtUtc.AddSeconds(5),
            [
                new StructuredCapturedValue(loteFieldId, Text: "Lote 15"),
                new StructuredCapturedValue(tareasFieldId, Choices: [choiceA]),
            ],
            "es-AR");

        var results = await Task.WhenAll(
            CaptureInScopeAsync(tenantId, capture1),
            CaptureInScopeAsync(tenantId, capture2));

        Assert.All(results, r => Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : null));
        var numbers = results.Select(r => r.Value.Number).Order().ToArray();
        Assert.Equal([1, 2], numbers);
        var displayNumbers = results.Select(r => r.Value.DisplayNumber).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["APL-000001", "APL-000002"], displayNumbers);

        var firstReceipt = results[0].Value;

        // Reintento idempotente con el mismo SourceKey y mismo contenido -> devuelve el mismo RecordId y número.
        var retrySame = await CaptureInScopeAsync(tenantId, capture1);
        Assert.True(retrySame.IsSuccess);
        Assert.Equal(firstReceipt.RecordId, retrySame.Value.RecordId);
        Assert.Equal(firstReceipt.Number, retrySame.Value.Number);
        Assert.Equal(firstReceipt.DisplayNumber, retrySame.Value.DisplayNumber);

        // Mismo SourceKey pero otro contenido -> ReplayConflict sin consumir número.
        var alteredCapture = capture1 with
        {
            Values =
            [
                new StructuredCapturedValue(loteFieldId, Text: "Lote adulterado"),
                new StructuredCapturedValue(tareasFieldId, Choices: [choiceC, choiceA]),
            ],
        };
        var replayConflict = await CaptureInScopeAsync(tenantId, alteredCapture);
        Assert.True(replayConflict.IsFailure);
        Assert.Equal(FormRecordErrors.ReplayConflictCode, replayConflict.Error.Code);

        // Verificamos las filas persistidas: empresas activas selladas y orden exacto de MultiChoice.
        await using var scope = factory.Services.CreateAsyncScope();
        using var _Scope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var storedRecord = await db.Set<FormRecord>().AsNoTracking().SingleAsync(r => r.Id == firstReceipt.RecordId, Ct);
        Assert.Contains(companyId, storedRecord.RespondentCompanyIds);

        var storedChoices = await db.Set<FormRecordValue>().AsNoTracking()
            .Where(v => v.RecordId == firstReceipt.RecordId && v.FieldId == tareasFieldId)
            .OrderBy(v => v.Position)
            .ToListAsync(Ct);
        Assert.Equal(2, storedChoices.Count);
        Assert.Equal((short)0, storedChoices[0].Position);
        Assert.Equal(choiceC.ChoiceId, storedChoices[0].ChoiceId);
        Assert.Equal("Cosecha", storedChoices[0].ChoiceLabel);
        Assert.Equal((short)1, storedChoices[1].Position);
        Assert.Equal(choiceA.ChoiceId, storedChoices[1].ChoiceId);
        Assert.Equal("Siembra", storedChoices[1].ChoiceLabel);

        var state = await db.Set<FormDefinitionState>().AsNoTracking().SingleAsync(s => s.DefinitionId == formId, Ct);
        Assert.Equal(2, state.LastRecordNumber);
    }

    [Fact]
    public async Task Catalog_capture_seals_fields_and_batch_source_option_texts_and_rejects_withdrawn_option_without_consuming_number()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Sellado catálogo");
        using var _ = client;

        // Catálogo fuente («Rubros») para un campo «De un catálogo».
        var rubros = await FormsTestData.CreateManualAsync(
            factory,
            tenantId,
            "Rubros",
            ("R-01", "Herbicida original"),
            ("R-02", "Fungicida original"));
        var rubroItems = await ListCatalogItemsAsync(tenantId, rubros.Id);
        var rubro1Id = rubroItems.Single(i => i.Code == "R-01").Id;
        var rubro2Id = rubroItems.Single(i => i.Code == "R-02").Id;

        // Catálogo principal («Insumos») con campo «De un catálogo» (Rubro) y campo de texto (Dosis), más valor numérico.
        Guid insumosId;
        Guid rubroFieldId;
        Guid dosisFieldId;
        Guid item1Id;
        Guid item2Id;
        Guid itemWithdrawnId;

        await using (var setupScope = factory.Services.CreateAsyncScope())
        {
            using var _t = setupScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var catalogService = setupScope.ServiceProvider.GetRequiredService<IFormCatalogService>();

            var created = await catalogService.CreateAsync(
                new CreateFormCatalogRequest(
                    "Insumos",
                    null,
                    FormCatalogSource.Manual,
                    FormCatalogValueType.DecimalNumber,
                    [],
                    null,
                    null,
                    null,
                    [
                        new FormCatalogFieldInput(null, "f_rubro", "rubro", "Rubro", FormCatalogFieldType.Catalog, rubros.Id, false, false, null, null, null),
                        new FormCatalogFieldInput(null, "f_dosis", "dosis", "Dosis", FormCatalogFieldType.Text, null, false, false, 60, null, null),
                    ]),
                Ct);
            Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
            insumosId = created.Value.Catalog.Id;
            rubroFieldId = created.Value.Catalog.Fields.Single(f => f.Name == "Rubro").Id;
            dosisFieldId = created.Value.Catalog.Fields.Single(f => f.Name == "Dosis").Id;

            var updated = await catalogService.UpdateAsync(
                new UpdateFormCatalogRequest(
                    insumosId,
                    "Insumos",
                    null,
                    true,
                    created.Value.Catalog.Version,
                    [
                        new FormCatalogItemInput(
                            null,
                            "i1",
                            "P-01",
                            "Glifosato",
                            "Bidón 20L",
                            "12.5",
                            true,
                            new Dictionary<Guid, JsonElement?>
                            {
                                [rubroFieldId] = JsonSerializer.SerializeToElement(rubro1Id),
                                [dosisFieldId] = JsonSerializer.SerializeToElement("2 L/ha"),
                            }),
                        new FormCatalogItemInput(
                            null,
                            "i2",
                            "P-02",
                            "Mancozeb",
                            "Bolsa 25kg",
                            "8",
                            true,
                            new Dictionary<Guid, JsonElement?>
                            {
                                [rubroFieldId] = JsonSerializer.SerializeToElement(rubro2Id),
                                [dosisFieldId] = JsonSerializer.SerializeToElement("1.5 kg/ha"),
                            }),
                        new FormCatalogItemInput(
                            null,
                            "i3",
                            "P-03",
                            "Paraquat retirado",
                            "Discontinuado",
                            "1",
                            false,
                            new Dictionary<Guid, JsonElement?>
                            {
                                [rubroFieldId] = JsonSerializer.SerializeToElement(rubro1Id),
                            }),
                    ],
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    [
                        new FormCatalogFieldInput(rubroFieldId, null, "rubro", "Rubro", FormCatalogFieldType.Catalog, rubros.Id, false, false, null, null, null),
                        new FormCatalogFieldInput(dosisFieldId, null, "dosis", "Dosis", FormCatalogFieldType.Text, null, false, false, 60, null, null),
                    ]),
                Ct);
            Assert.True(updated.IsSuccess, updated.IsFailure ? updated.Error.Code : null);
            item1Id = updated.Value.ItemIdentityMap.Single(i => i.LocalId == "i1").ItemId;
            item2Id = updated.Value.ItemIdentityMap.Single(i => i.LocalId == "i2").ItemId;
            itemWithdrawnId = updated.Value.ItemIdentityMap.Single(i => i.LocalId == "i3").ItemId;
        }

        var (formId, versionId, questions) = await CreateAndActivateFormAsync(
            client,
            tenantId,
            ownerId,
            "Control de insumos",
            "INS",
            FormAudience.Both,
            [
                new
                {
                    type = "MultiChoice",
                    label = "Insumos aplicados",
                    required = true,
                    minSelections = 1,
                    maxSelections = 5,
                    catalogId = insumosId,
                },
            ]);
        var insumosQuestionId = questions[0].GetProperty("fieldId").GetGuid();

        // 1) Elegir una opción dada de baja después de mandar -> OptionWithdrawn nombrando la pregunta y SIN emitir número.
        var withdrawnAttempt = await CaptureInScopeAsync(
            tenantId,
            new StructuredRecordCapture(
                $"whatsapp:{Guid.CreateVersion7():D}",
                formId,
                versionId,
                StructuredRecipient.Member(ownerId),
                new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc),
                [
                    new StructuredCapturedValue(
                        insumosQuestionId,
                        Choices:
                        [
                            new StructuredChosenOption(itemWithdrawnId, "Paraquat retirado", insumosId, "P-03", "Discontinuado", "1"),
                        ]),
                ],
                "es-AR"));
        Assert.True(withdrawnAttempt.IsFailure);
        Assert.Equal(FormRecordErrors.OptionWithdrawnCode, withdrawnAttempt.Error.Code);
        Assert.Equal("Insumos aplicados", withdrawnAttempt.Error.Metadata?["fieldLabel"]);

        await using (var afterRejectedScope = factory.Services.CreateAsyncScope())
        {
            using var _r = afterRejectedScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var rejectedDb = afterRejectedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await rejectedDb.Set<FormRecordCatalogField>().AsNoTracking().CountAsync(f => f.DefinitionId == formId, Ct));
        }

        // 2) Captura válida con una opción y luego con dos opciones activas -> la primera recibe número #1 (confirmando que el rechazo anterior
        // no consumió número) y QueryCounter demuestra lectura en lote sin N+1 de opciones fuente («De un catálogo»).
        var queryCounter = new QueryCounter();
        await using var countedHost = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddDbContext<ApplicationDbContext>(o => o.AddInterceptors(queryCounter))));

        int queriesWithOneItem;
        Guid singleRecordId;
        await using (var s1 = countedHost.Services.CreateAsyncScope())
        {
            s1.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            queryCounter.Target = s1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            queryCounter.Reset();
            var r1 = await s1.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(
                new StructuredRecordCapture(
                    $"whatsapp:{Guid.CreateVersion7():D}",
                    formId,
                    versionId,
                    StructuredRecipient.Member(ownerId),
                    new DateTime(2026, 12, 3, 19, 2, 0, DateTimeKind.Utc),
                    [
                        new StructuredCapturedValue(
                            insumosQuestionId,
                            Choices: [new StructuredChosenOption(item1Id, "Glifosato", insumosId, "P-01", "Bidón 20L", "12.5")]),
                    ],
                    "es-AR"),
                Ct);
            queriesWithOneItem = queryCounter.Count;
            Assert.True(r1.IsSuccess, r1.IsFailure ? r1.Error.Code : null);
            Assert.Equal(1, r1.Value.Number);
            Assert.Equal("INS-000001", r1.Value.DisplayNumber);
            singleRecordId = r1.Value.RecordId;
        }

        int queriesWithTwoItems;
        Domain.Results.Result<StructuredRecordReceipt> validCapture;
        await using (var s2 = countedHost.Services.CreateAsyncScope())
        {
            s2.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            queryCounter.Target = s2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            queryCounter.Reset();
            validCapture = await s2.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(
                new StructuredRecordCapture(
                    $"whatsapp:{Guid.CreateVersion7():D}",
                    formId,
                    versionId,
                    StructuredRecipient.Member(ownerId),
                    new DateTime(2026, 12, 3, 19, 5, 0, DateTimeKind.Utc),
                    [
                        new StructuredCapturedValue(
                            insumosQuestionId,
                            Choices:
                            [
                                new StructuredChosenOption(item2Id, "Mancozeb", insumosId, "P-02", "Bolsa 25kg", "8"),
                                new StructuredChosenOption(item1Id, "Glifosato", insumosId, "P-01", "Bidón 20L", "12.5"),
                            ]),
                    ],
                    "es-AR"),
                Ct);
            queriesWithTwoItems = queryCounter.Count;
        }
        Assert.True(validCapture.IsSuccess, validCapture.IsFailure ? validCapture.Error.Code : null);
        Assert.Equal(2, validCapture.Value.Number);
        Assert.Equal("INS-000002", validCapture.Value.DisplayNumber);
        Assert.Equal(queriesWithOneItem, queriesWithTwoItems);
        Assert.NotEqual(Guid.Empty, singleRecordId);

        // 3) Editamos tanto el catálogo fuente («Rubros») como el catálogo «Insumos»: los datos sellados en FormRecordValues NO cambian.
        await using (var editScope = factory.Services.CreateAsyncScope())
        {
            using var _t = editScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var catalogService = editScope.ServiceProvider.GetRequiredService<IFormCatalogService>();
            var currentRubros = (await catalogService.GetAsync(rubros.Id, Ct)).Value;
            var renamedRubros = await catalogService.UpdateAsync(
                new UpdateFormCatalogRequest(
                    rubros.Id,
                    "Rubros",
                    null,
                    true,
                    currentRubros.Version,
                    [
                        new FormCatalogItemInput(rubro1Id, null, "R-01", "Herbicida RENOMBRADO", null, null, true),
                        new FormCatalogItemInput(rubro2Id, null, "R-02", "Fungicida RENOMBRADO", null, null, true),
                    ],
                    null,
                    null,
                    null,
                    null,
                    null,
                    null),
                Ct);
            Assert.True(renamedRubros.IsSuccess);
        }

        await using var verifyScope = factory.Services.CreateAsyncScope();
        using var _v = verifyScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedRows = await db.Set<FormRecordValue>().AsNoTracking()
            .Where(v => v.RecordId == validCapture.Value.RecordId)
            .OrderBy(v => v.Position)
            .ToListAsync(Ct);

        Assert.Equal(2, savedRows.Count);
        Assert.Equal("Mancozeb", savedRows[0].ChoiceLabel);
        Assert.Equal("P-02", savedRows[0].ChoiceCode);
        Assert.Equal("Bolsa 25kg", savedRows[0].ChoiceDetail);
        Assert.Equal("8", savedRows[0].ChoiceValue);

        var sealedFields0 = FormSealedChoiceField.ListFromJson(savedRows[0].ChoiceFields);
        Assert.Equal(2, sealedFields0.Count);
        Assert.Equal("Fungicida original", sealedFields0.Single(f => f.Name == "Rubro").Value.GetString());
        Assert.Equal("1.5 kg/ha", sealedFields0.Single(f => f.Name == "Dosis").Value.GetString());

        var sealedFields1 = FormSealedChoiceField.ListFromJson(savedRows[1].ChoiceFields);
        Assert.Equal("Herbicida original", sealedFields1.Single(f => f.Name == "Rubro").Value.GetString());
        Assert.Equal("2 L/ha", sealedFields1.Single(f => f.Name == "Dosis").Value.GetString());

        // E15 · B3 (F15): dos capturas consecutivas (con una y dos opciones) dejan exactamente los dos campos sellados sin duplicar.
        var registeredCatalogFields = await db.Set<FormRecordCatalogField>().AsNoTracking()
            .Where(f => f.DefinitionId == formId && f.FieldId == insumosQuestionId)
            .OrderBy(f => f.Position)
            .ToListAsync(Ct);
        Assert.Collection(
            registeredCatalogFields,
            f =>
            {
                Assert.Equal(rubroFieldId, f.CatalogFieldId);
                Assert.Equal("rubro", f.Key);
                Assert.Equal("Rubro", f.Name);
                Assert.Equal(FormCatalogFieldType.Catalog, f.Type);
                Assert.Equal(0, f.Position);
            },
            f =>
            {
                Assert.Equal(dosisFieldId, f.CatalogFieldId);
                Assert.Equal("dosis", f.Key);
                Assert.Equal("Dosis", f.Name);
                Assert.Equal(FormCatalogFieldType.Text, f.Type);
                Assert.Equal(1, f.Position);
            });
    }

    [Fact]
    public async Task Cross_organization_isolation_prevents_capturing_reading_or_offering_across_tenants()
    {
        var (clientA, tenantA, ownerA) = await FormsTestData.BusinessAsync(factory, "Org A Captura");
        var (clientB, tenantB, ownerB) = await FormsTestData.BusinessAsync(factory, "Org B Captura");
        using var _a = clientA;
        using var _b = clientB;

        var catalogA = await FormsTestData.CreateManualAsync(factory, tenantA, "Lotes A", ("A-1", "Secreto Org A"));
        var catalogB = await FormsTestData.CreateManualAsync(factory, tenantB, "Lotes B", ("B-1", "Propio Org B"));
        var itemsA = await ListCatalogItemsAsync(tenantA, catalogA.Id);
        var itemsB = await ListCatalogItemsAsync(tenantB, catalogB.Id);

        var (formA, versionA, questionsA) = await CreateAndActivateFormAsync(
            clientA,
            tenantA,
            ownerA,
            "Formulario A",
            "ORA",
            FormAudience.Both,
            [
                new { type = "Choice", label = "Lote", required = true, catalogId = catalogA.Id },
            ]);
        var (formB, versionB, questionsB) = await CreateAndActivateFormAsync(
            clientB,
            tenantB,
            ownerB,
            "Formulario B",
            "ORB",
            FormAudience.Both,
            [
                new { type = "Choice", label = "Lote", required = true, catalogId = catalogB.Id },
            ]);

        var fieldA = questionsA[0].GetProperty("fieldId").GetGuid();
        var itemA = itemsA[0];
        var fieldB = questionsB[0].GetProperty("fieldId").GetGuid();
        var itemB = itemsB[0];

        var savedA = await CaptureInScopeAsync(
            tenantA,
            new StructuredRecordCapture(
                $"whatsapp:{Guid.CreateVersion7():D}",
                formA,
                versionA,
                StructuredRecipient.Member(ownerA),
                new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc),
                [new StructuredCapturedValue(fieldA, Choices: [new StructuredChosenOption(itemA.Id, itemA.Text, catalogA.Id, itemA.Code)])],
                "es-AR"));
        Assert.True(savedA.IsSuccess);

        var savedB = await CaptureInScopeAsync(
            tenantB,
            new StructuredRecordCapture(
                $"whatsapp:{Guid.CreateVersion7():D}",
                formB,
                versionB,
                StructuredRecipient.Member(ownerB),
                new DateTime(2026, 12, 3, 20, 1, 0, DateTimeKind.Utc),
                [new StructuredCapturedValue(fieldB, Choices: [new StructuredChosenOption(itemB.Id, itemB.Text, catalogB.Id, itemB.Code)])],
                "es-AR"));
        Assert.True(savedB.IsSuccess);

        // Intentar capturar en el alcance de Org B apuntando a la versión de Org A es rechazado y no escribe filas.
        var crossCapture = await CaptureInScopeAsync(
            tenantB,
            new StructuredRecordCapture(
                $"whatsapp:{Guid.CreateVersion7():D}",
                formA,
                versionA,
                StructuredRecipient.Member(ownerB),
                new DateTime(2026, 12, 3, 20, 2, 0, DateTimeKind.Utc),
                [new StructuredCapturedValue(fieldA, Choices: [new StructuredChosenOption(itemA.Id, itemA.Text, catalogA.Id, itemA.Code)])],
                "es-AR"));
        Assert.True(crossCapture.IsFailure);
        Assert.Equal(FormRecordErrors.InvalidResponseCode, crossCapture.Error.Code);

        // La oferta en Org B jamás ve formularios ni opciones de Org A.
        await using (var offerScope = factory.Services.CreateAsyncScope())
        {
            offerScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantB, TenantKind.Business);
            var source = offerScope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
            Assert.Null(await source.FindSendableAsync(StructuredRecipient.Member(ownerB), formA, versionA, Ct));

            var listB = await source.ListSendableAsync(StructuredRecipient.Member(ownerB), new ListFormsRequest { Page = 1, PageSize = 20 }, Ct);
            Assert.DoesNotContain(listB.Items, f => f.DefinitionId == formA);
            var sendableB = await source.FindSendableAsync(StructuredRecipient.Member(ownerB), formB, versionB, Ct);
            Assert.NotNull(sendableB);
            Assert.All(sendableB.Offers.Values.SelectMany(o => o), opt => Assert.NotEqual("Secreto Org A", opt.Text));
        }

        // RLS en PostgreSQL con conexión de runtime: cada organización ve exactamente su respuesta y su valor; sin tenant ve 0.
        await using var runtime = new NpgsqlConnection(factory.RuntimeConnectionString);
        await runtime.OpenAsync(Ct);
        foreach (var table in new[] { "FormRecords", "FormRecordValues" })
        {
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantA, table, Ct));
            Assert.Equal(1L, await CountRowsAsTenantAsync(runtime, tenantB, table, Ct));
            Assert.Equal(0L, await CountRowsAsTenantAsync(runtime, null, table, Ct));
        }
    }

    [Fact]
    public async Task Capture_takes_the_form_state_before_its_catalogs_like_a_new_publication_so_they_never_deadlock()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Orden de locks captura");
        using var _ = client;
        var lots = await FormsTestData.CreateManualAsync(factory, tenantId, "Lotes", ("L-1", "Lote norte"));
        var lot = (await ListCatalogItemsAsync(tenantId, lots.Id)).Single();
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(client, tenantId, ownerId, "Recorrida", "REC",
            FormAudience.Both, [new { type = "Choice", label = "Lote", required = true, catalogId = lots.Id }]);
        var fieldId = questions[0].GetProperty("fieldId").GetGuid();

        // Una publicación nueva tiene la fila del estado y todavía no tomó el catálogo de su borrador.
        var (connection, publication) = await FormsTestData.HoldFormStateAsync(factory, tenantId, formId);
        await using var __ = connection;
        await using var ___ = publication;

        var capture = CaptureInScopeAsync(tenantId, new StructuredRecordCapture(
            $"whatsapp:{Guid.CreateVersion7():D}",
            formId,
            versionId,
            StructuredRecipient.Member(ownerId),
            new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc),
            [new StructuredCapturedValue(fieldId, Choices: [new StructuredChosenOption(lot.Id, lot.Text, lots.Id, lot.Code)])],
            "es-AR"));
        await FormsTestData.WaitForFormStateWaiterAsync(factory);

        // La respuesta espera el estado sin haber tomado el catálogo: la publicación lo toma y las dos terminan.
        await using (var takeCatalog = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(hashtextextended(@key, 0))", connection, publication))
        {
            takeCatalog.Parameters.AddWithValue("key", AdvisoryLockKeys.For(tenantId, "forms-catalog", lots.Id));
            Assert.True((bool)(await takeCatalog.ExecuteScalarAsync(Ct))!);
        }

        await publication.CommitAsync(Ct);
        var captured = await capture;
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        Assert.Equal(1, captured.Value.Number);
    }

    private async Task<IReadOnlyList<FormCatalogItemRow>> ListCatalogItemsAsync(Guid tenantId, Guid catalogId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var res = await scope.ServiceProvider.GetRequiredService<IFormCatalogService>()
            .ListItemsAsync(catalogId, new ListFormCatalogItemsRequest { Page = 1, PageSize = 50 }, Ct);
        Assert.True(res.IsSuccess, res.IsFailure ? res.Error.Code : null);
        return res.Value.Items;
    }

    private async Task<Domain.Results.Result<StructuredRecordReceipt>> CaptureInScopeAsync(
        Guid tenantId,
        StructuredRecordCapture capture,
        IServiceProvider? hostServices = null)
    {
        await using var scope = (hostServices ?? factory.Services).CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(capture, Ct);
    }

    private async Task<(Guid FormId, Guid VersionId, JsonElement[] Questions)> CreateAndActivateFormAsync(
        HttpClient client,
        Guid tenantId,
        Guid ownerId,
        string name,
        string prefix,
        FormAudience audience,
        object[] questions,
        IServiceProvider? hostServices = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new
            {
                name,
                prefix,
                audience = audience.ToString(),
                submitLabel = "Enviar",
                questions,
            }),
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        Guid formId;
        using (var res = await client.SendAsync(req, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, res.StatusCode);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct));
            formId = doc.RootElement.GetProperty("id").GetGuid();
        }

        // Sellamos y activamos la versión 1 en la base de la organización para probar la captura de forma aislada de Meta.
        Guid versionId = Guid.Empty;
        await using (var scope = (hostServices ?? factory.Services).CreateAsyncScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var uow = scope.ServiceProvider.GetRequiredService<Application.Interfaces.Persistence.IUnitOfWork>();
            var saved = await uow.ExecuteInTransactionAsync(async ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var nowUtc = new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc);
                var definition = await db.Set<FormDefinition>().SingleAsync(d => d.Id == formId, ct);
                var state = await db.Set<FormDefinitionState>().SingleAsync(s => s.DefinitionId == formId, ct);
                state.LockPrefix(nowUtc);
                var version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
                versionId = version.Id;
                var publication = FormPublication.Create(formId, version.Id, ownerId, nowUtc);
                Assert.True(publication.BeginPreparing().IsSuccess);
                Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
                db.Add(version);
                db.Add(publication);
                return Domain.Results.Result.Success();
            }, Application.Interfaces.Persistence.CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{formId}", Ct);
        var qArray = detail.GetProperty("questions").EnumerateArray().Select(e => e.Clone()).ToArray();
        return (formId, versionId, qArray);
    }

    private static async Task<long> CountRowsAsTenantAsync(NpgsqlConnection connection, Guid? tenantId, string table, CancellationToken ct)
    {
        await using var tx = await connection.BeginTransactionAsync(ct);
        await using (var setScope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            setScope.Parameters.AddWithValue("tenant", tenantId?.ToString("D") ?? string.Empty);
            await setScope.ExecuteScalarAsync(ct);
        }

        await using var count = new NpgsqlCommand($"SELECT COUNT(*) FROM tenant.\"{table}\"", connection, tx);
        var result = (long)(await count.ExecuteScalarAsync(ct))!;
        await tx.RollbackAsync(ct);
        return result;
    }
}
