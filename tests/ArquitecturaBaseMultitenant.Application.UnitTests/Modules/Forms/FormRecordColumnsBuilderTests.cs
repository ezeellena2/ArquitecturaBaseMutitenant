using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B3 (precisión 1, decisión 264 y F15): construcción de columnas y subcolumnas de respuestas una vez por pedido, sin releer
/// JSON por fila ni mezclar publicaciones concurrentes, y registro idempotente de <see cref="FormRecordCatalogField"/> en la captura.
/// </summary>
public sealed class FormRecordColumnsBuilderTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Builds_active_questions_then_retired_deserializing_each_version_once_and_computing_sortable_and_search_labels()
    {
        var definitionId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();
        var v2Id = Guid.NewGuid();
        var v3Id = Guid.NewGuid();

        var qClient = Guid.NewGuid();
        var qNotes = Guid.NewGuid();
        var qAmount = Guid.NewGuid();
        var qFaults = Guid.NewGuid();
        var qRetiredOld = Guid.NewGuid();
        var qRetiredRecent = Guid.NewGuid();

        var v1Json = SerializeQuestions(
            Question(qRetiredOld, FormQuestionType.ShortText, "Contacto viejo"),
            Question(qClient, FormQuestionType.ShortText, "Cliente v1"),
            Question(qAmount, FormQuestionType.Number, "Monto v1", decimals: 0));
        var v2Json = SerializeQuestions(
            Question(qClient, FormQuestionType.ShortText, "Cliente v2"),
            Question(qRetiredRecent, FormQuestionType.LongText, "Detalle interno"),
            Question(qAmount, FormQuestionType.Number, "Monto v2", decimals: 2));
        var v3Json = SerializeQuestions(
            Question(qAmount, FormQuestionType.Number, "Monto estimado", decimals: 2),
            Question(qClient, FormQuestionType.ShortText, "Cliente"),
            Question(qFaults, FormQuestionType.MultiChoice, "Fallas", options: [new(Guid.NewGuid(), "Frío")]),
            Question(qNotes, FormQuestionType.LongText, "Observaciones"));

        var deserializeCountByJson = new Dictionary<string, int>(StringComparer.Ordinal);
        IReadOnlyList<FormDraftQuestion> CountingDeserializer(string json)
        {
            deserializeCountByJson[json] = deserializeCountByJson.GetValueOrDefault(json) + 1;
            return FormDraft.QuestionsFromJson(json);
        }

        var schema = FormRecordColumnsBuilder.Build(
            new FormRecordSchemaSourceRow(
                definitionId,
                DraftName: "Nombre borrador no publicado",
                Prefix: "VIS",
                ActiveVersionId: v3Id,
                PublishedVersions:
                [
                    new FormRecordVersionSnapshotRow(v1Id, 1, "Visita v1", v1Json),
                    new FormRecordVersionSnapshotRow(v2Id, 2, "Visita v2", v2Json),
                    new FormRecordVersionSnapshotRow(v3Id, 3, "Visita a cliente", v3Json),
                ],
                SealedCatalogFields: [],
                CatalogsById: new Dictionary<Guid, FormRecordCatalogSummaryRow>()),
            CountingDeserializer);

        // Cada versión publicada se deserializa exactamente una vez por pedido.
        Assert.Equal(3, deserializeCountByJson.Count);
        Assert.All(deserializeCountByJson.Values, count => Assert.Equal(1, count));

        // El nombre visible sale de la versión activa publicada, nunca del borrador.
        Assert.Equal("Visita a cliente", schema.Response.FormName);
        Assert.Equal("VIS", schema.Response.Prefix);
        Assert.Equal(3, schema.Response.ActiveVersionNumber);
        Assert.Equal([3, 2, 1], schema.Response.Versions);
        Assert.Equal(["Observaciones", "Detalle interno"], schema.Response.SearchLabels);

        // Primero el orden de la versión activa (Monto, Cliente, Fallas, Observaciones) y después las retiradas (más reciente primero).
        Assert.Collection(
            schema.Response.Columns,
            col =>
            {
                Assert.Equal($"field:{qAmount:D}", col.Key);
                Assert.Equal("Monto estimado", col.Label);
                Assert.Equal(FormQuestionType.Number, col.Type);
                Assert.False(col.Retired);
                Assert.True(col.Sortable);
                Assert.Equal(2, col.Decimals);
                Assert.Null(col.CatalogField);
            },
            col =>
            {
                Assert.Equal($"field:{qClient:D}", col.Key);
                Assert.Equal("Cliente", col.Label);
                Assert.False(col.Retired);
                Assert.True(col.Sortable);
            },
            col =>
            {
                Assert.Equal($"field:{qFaults:D}", col.Key);
                Assert.Equal("Fallas", col.Label);
                Assert.Equal(FormQuestionType.MultiChoice, col.Type);
                Assert.False(col.Retired);
                Assert.False(col.Sortable);
            },
            col =>
            {
                Assert.Equal($"field:{qNotes:D}", col.Key);
                Assert.Equal("Observaciones", col.Label);
                Assert.Equal(FormQuestionType.LongText, col.Type);
                Assert.False(col.Retired);
                Assert.True(col.Sortable);
            },
            col =>
            {
                Assert.Equal($"field:{qRetiredRecent:D}", col.Key);
                Assert.Equal("Detalle interno", col.Label);
                Assert.True(col.Retired);
                Assert.True(col.Sortable);
            },
            col =>
            {
                Assert.Equal($"field:{qRetiredOld:D}", col.Key);
                Assert.Equal("Contacto viejo", col.Label);
                Assert.True(col.Retired);
                Assert.True(col.Sortable);
            });

        // Las versiones donde existió cada pregunta quedan resueltas en memoria para notAsked/unanswered.
        Assert.Equal(new[] { v1Id, v2Id, v3Id }.Order(), schema.QuestionsById[qClient].AskedInVersionIds.Order());
        Assert.Equal([v2Id], schema.QuestionsById[qRetiredRecent].AskedInVersionIds);
        Assert.Equal([v1Id], schema.QuestionsById[qRetiredOld].AskedInVersionIds);
    }

    [Fact]
    public void Builds_subcolumns_for_active_removed_and_legacy_sealed_catalog_fields_and_respects_multichoice_sortability()
    {
        var definitionId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();
        var catalogClients = Guid.NewGuid();
        var catalogParts = Guid.NewGuid();

        var qClient = Guid.NewGuid();
        var qParts = Guid.NewGuid();

        var fCuit = Guid.NewGuid();
        var fRemovedZone = Guid.NewGuid();
        var fLegacyOnly = Guid.NewGuid();
        var fStock = Guid.NewGuid();

        var v1Json = SerializeQuestions(
            Question(qClient, FormQuestionType.Choice, "Cliente", catalogId: catalogClients),
            Question(qParts, FormQuestionType.MultiChoice, "Repuestos", catalogId: catalogParts));

        var schema = FormRecordColumnsBuilder.Build(
            new FormRecordSchemaSourceRow(
                definitionId,
                DraftName: "Pedido",
                Prefix: "PED",
                ActiveVersionId: v1Id,
                PublishedVersions: [new FormRecordVersionSnapshotRow(v1Id, 1, "Pedido", v1Json)],
                SealedCatalogFields:
                [
                    // Presente tanto en el catálogo como en FormRecordCatalogFields: no debe duplicarse.
                    new FormRecordSealedCatalogFieldRow(qClient, fCuit, "cuit", "CUIT viejo", FormCatalogFieldType.Text, 0),
                    // Campo que solo selló una respuesta vieja y ya no figura en el catálogo actual: igual aparece.
                    new FormRecordSealedCatalogFieldRow(qClient, fLegacyOnly, "legajo_antiguo", "Legajo antiguo", FormCatalogFieldType.WholeNumber, 5),
                    new FormRecordSealedCatalogFieldRow(qParts, fStock, "stock", "Stock", FormCatalogFieldType.WholeNumber, 0),
                ],
                CatalogsById: new Dictionary<Guid, FormRecordCatalogSummaryRow>
                {
                    [catalogClients] = new(
                        catalogClients,
                        "Clientes",
                        FormCatalogSource.Manual,
                        FormCatalogValueType.Text,
                        [
                            new FormCatalogField(fCuit, "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, 20, null, null, Position: 0, IsActive: true),
                            new FormCatalogField(fRemovedZone, "zona", "Zona", FormCatalogFieldType.Text, null, false, false, 40, null, null, Position: 1, IsActive: false),
                        ]),
                    [catalogParts] = new(
                        catalogParts,
                        "Repuestos",
                        FormCatalogSource.Manual,
                        FormCatalogValueType.DecimalNumber,
                        [
                            new FormCatalogField(fStock, "stock", "Stock", FormCatalogFieldType.WholeNumber, null, false, false, null, null, null, Position: 0, IsActive: true),
                        ]),
                }));

        Assert.Collection(
            schema.Response.Columns,
            col =>
            {
                Assert.Equal($"field:{qClient:D}", col.Key);
                Assert.Equal("Cliente", col.Label);
                Assert.True(col.Sortable);
                Assert.Null(col.CatalogField);
            },
            col =>
            {
                Assert.Equal($"field:{qClient:D}:cuit", col.Key);
                Assert.Equal("Cliente · CUIT", col.Label);
                Assert.Equal(FormQuestionType.Choice, col.Type);
                Assert.False(col.Retired);
                Assert.True(col.Sortable);
                Assert.Equal(new FormRecordCatalogFieldResponse(fCuit, "cuit", "CUIT"), col.CatalogField);
            },
            col =>
            {
                // El campo quitado del catálogo sigue en su posición, marcado como retirado.
                Assert.Equal($"field:{qClient:D}:zona", col.Key);
                Assert.Equal("Cliente · Zona", col.Label);
                Assert.True(col.Retired);
                Assert.True(col.Sortable);
                Assert.Equal(new FormRecordCatalogFieldResponse(fRemovedZone, "zona", "Zona"), col.CatalogField);
            },
            col =>
            {
                // El campo que solo selló una respuesta vieja aparece sin necesidad de recorrer respuestas.
                Assert.Equal($"field:{qClient:D}:legajo_antiguo", col.Key);
                Assert.Equal("Cliente · Legajo antiguo", col.Label);
                Assert.True(col.Retired);
                Assert.True(col.Sortable);
                Assert.Equal(new FormRecordCatalogFieldResponse(fLegacyOnly, "legajo_antiguo", "Legajo antiguo"), col.CatalogField);
            },
            col =>
            {
                Assert.Equal($"field:{qParts:D}", col.Key);
                Assert.Equal("Repuestos", col.Label);
                Assert.False(col.Sortable);
            },
            col =>
            {
                // Decisión 264: un dato sellado bajo «elegir varias» tiene múltiples valores y NO ordena.
                Assert.Equal($"field:{qParts:D}:stock", col.Key);
                Assert.Equal("Repuestos · Stock", col.Label);
                Assert.Equal(FormQuestionType.MultiChoice, col.Type);
                Assert.False(col.Retired);
                Assert.False(col.Sortable);
                Assert.Equal(new FormRecordCatalogFieldResponse(fStock, "stock", "Stock"), col.CatalogField);
            });

        Assert.Equal(FormCatalogFieldType.WholeNumber, schema.SubcolumnsById[(qClient, fLegacyOnly)].Type);
    }

    [Fact]
    public void A_filter_field_brings_its_role_to_its_subcolumn_and_an_answer_sealed_before_the_E16_reads_as_data()
    {
        var versionId = Guid.NewGuid();
        var catalogId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var cuit = Guid.NewGuid();
        var zone = Guid.NewGuid();
        var legacy = Guid.NewGuid();
        var schema = FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(
            Guid.NewGuid(),
            DraftName: "Visitas",
            Prefix: "VIS",
            ActiveVersionId: versionId,
            PublishedVersions: [new FormRecordVersionSnapshotRow(versionId, 1, "Visitas",
                SerializeQuestions(Question(questionId, FormQuestionType.Choice, "Cliente", catalogId: catalogId)))],
            SealedCatalogFields: [new FormRecordSealedCatalogFieldRow(questionId, legacy, "legajo", "Legajo", FormCatalogFieldType.Text, 5)],
            CatalogsById: new Dictionary<Guid, FormRecordCatalogSummaryRow>
            {
                [catalogId] = new(catalogId, "Clientes", FormCatalogSource.Manual, FormCatalogValueType.Text,
                [
                    new FormCatalogField(cuit, "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, null, null, null, 0, true),
                    new FormCatalogField(zone, "zona", "Zona", FormCatalogFieldType.Text, null, false, false, null, null, null, 1, true,
                        FormCatalogFieldRole.Filter),
                ]),
            }));

        // Precisión 10: la planilla oculta por defecto la subcolumna de un filtro; el campo que el catálogo ya no tiene es un dato.
        Assert.Equal(
            [
                (null, FormCatalogFieldRole.Data),
                ((Guid?)cuit, FormCatalogFieldRole.Data),
                (zone, FormCatalogFieldRole.Filter),
                (legacy, FormCatalogFieldRole.Data),
            ],
            schema.Response.Columns.Select(column => (column.CatalogField?.Id, column.CatalogField?.Role ?? FormCatalogFieldRole.Data)));
        Assert.Equal(FormCatalogFieldRole.Filter, schema.SubcolumnsById[(questionId, zone)].Role);

        // Una respuesta sellada antes de la E16 no trae el papel y se lee como dato; la de ahora trae el del filtro.
        var old = $$"""[{"id":"{{zone:D}}","key":"zona","name":"Zona","type":"Text","value":"Norte"}]""";
        var current = FormSealedChoiceField.ToJson([new FormSealedChoiceField(zone, "zona", "Zona", FormCatalogFieldType.Text,
            JsonSerializer.SerializeToElement("Norte"), FormCatalogFieldRole.Filter)]);
        FormCatalogFieldRole RoleOf(string choiceFields)
        {
            var values = FormRecordRowBuilder.BuildValues(schema, versionId,
                [new FormRecordValueRow(Guid.NewGuid(), questionId, 0, FormQuestionType.Choice, null, null, null, null, Guid.NewGuid(),
                    "Acme", catalogId, "A", null, null, choiceFields)]);
            var choice = Assert.Single(Assert.IsType<FormRecordChoicesValueResponse>(values[questionId]).Choices);
            return Assert.Single(choice.Fields).Role;
        }

        Assert.Equal(FormCatalogFieldRole.Data, RoleOf(old));
        Assert.Equal(FormCatalogFieldRole.Filter, RoleOf(current));
    }

    [Fact]
    public void Ignores_concurrent_version_newer_than_active_version_and_handles_unpublished_form()
    {
        var definitionId = Guid.NewGuid();
        var v1Id = Guid.NewGuid();
        var v2ConcurrentId = Guid.NewGuid();
        var qV1 = Guid.NewGuid();
        var qV2New = Guid.NewGuid();

        var v1Json = SerializeQuestions(Question(qV1, FormQuestionType.ShortText, "Lote"));
        var v2Json = SerializeQuestions(
            Question(qV1, FormQuestionType.ShortText, "Lote"),
            Question(qV2New, FormQuestionType.ShortText, "Pregunta de publicación en curso"));

        var deserializeCalls = 0;
        var schema = FormRecordColumnsBuilder.Build(
            new FormRecordSchemaSourceRow(
                definitionId,
                DraftName: "Borrador v2",
                Prefix: "LOT",
                ActiveVersionId: v1Id,
                PublishedVersions:
                [
                    new FormRecordVersionSnapshotRow(v1Id, 1, "Parte v1", v1Json),
                    new FormRecordVersionSnapshotRow(v2ConcurrentId, 2, "Parte v2", v2Json),
                ],
                SealedCatalogFields: [],
                CatalogsById: new Dictionary<Guid, FormRecordCatalogSummaryRow>()),
            json =>
            {
                deserializeCalls++;
                return FormDraft.QuestionsFromJson(json);
            });

        Assert.Equal(1, deserializeCalls);
        Assert.Equal([1], schema.Response.Versions);
        Assert.Equal([v1Id], schema.VersionIds);
        var singleCol = Assert.Single(schema.Response.Columns);
        Assert.Equal($"field:{qV1:D}", singleCol.Key);

        // Formulario aún sin versión publicada activa -> esquema vacío sin error ni escrituras.
        var unpublished = FormRecordColumnsBuilder.Build(
            new FormRecordSchemaSourceRow(
                definitionId,
                DraftName: "Borrador inicial",
                Prefix: "INI",
                ActiveVersionId: null,
                PublishedVersions: [new FormRecordVersionSnapshotRow(v2ConcurrentId, 1, "Intento pendiente", v2Json)],
                SealedCatalogFields: [],
                CatalogsById: new Dictionary<Guid, FormRecordCatalogSummaryRow>()));

        Assert.Null(unpublished.Response.ActiveVersionNumber);
        Assert.Equal("Borrador inicial", unpublished.Response.FormName);
        Assert.Empty(unpublished.Response.Columns);
        Assert.Empty(unpublished.Response.Versions);
        Assert.Empty(unpublished.VersionIds);
    }

    [Fact]
    public async Task Capture_registers_sealed_catalog_fields_without_duplicates_and_skips_when_capture_fails()
    {
        var userId = Guid.NewGuid();
        var catalog = FormCatalog.CreateManual("Proveedores", null, FormCatalogValueType.Text);
        var changedFields = catalog.ChangeFields(
            [
                new FormCatalogFieldDraft(null, "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, 20, null, null),
                new FormCatalogFieldDraft(null, "cupo", "Cupo", FormCatalogFieldType.WholeNumber, null, false, false, null, null, null,
                    FormCatalogFieldRole.Filter),
                new FormCatalogFieldDraft(null, "sin_sellar", "Sin sellar", FormCatalogFieldType.Text, null, false, false, 40, null, null),
            ],
            name => name);
        Assert.True(changedFields.IsSuccess);
        var cuitField = changedFields.Value[0];
        var cupoField = changedFields.Value[1];

        var itemA = FormCatalogItem.Create(catalog, 0, "PR-1", "Aceros Rosario", null, null, isActive: true, position: 0).Value;
        Assert.True(itemA.SetFieldValues(catalog, 0, new Dictionary<Guid, JsonElement?>
        {
            [cuitField.Id] = JsonSerializer.SerializeToElement("30-71000001-1"),
            [cupoField.Id] = JsonSerializer.SerializeToElement("1500"),
        }).IsSuccess);
        var itemB = FormCatalogItem.Create(catalog, 1, "PR-2", "Bulones Sur", null, null, isActive: true, position: 1).Value;
        Assert.True(itemB.SetFieldValues(catalog, 1, new Dictionary<Guid, JsonElement?>
        {
            [cuitField.Id] = JsonSerializer.SerializeToElement("30-71000002-9"),
            [cupoField.Id] = JsonSerializer.SerializeToElement("2000"),
        }).IsSuccess);
        var withdrawnItem = FormCatalogItem.Create(catalog, 2, "PR-3", "Retirado", null, null, isActive: false, position: 2).Value;

        var nowUtc = new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);
        var definition = FormDefinition.Create(
            "Compra",
            "CMP",
            FormAudience.Both,
            "Enviar",
            [
                new FormDraftQuestionInput(
                    null,
                    FormQuestionType.MultiChoice,
                    "Proveedor",
                    null,
                    Required: true,
                    MaxLength: null,
                    Decimals: null,
                    MinSelections: 1,
                    MaxSelections: 3,
                    CatalogId: catalog.Id,
                    Presentation: null,
                    Options: null),
            ],
            []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(nowUtc);
        var version = FormVersion.Seal(definition, 1, userId, nowUtc).Value;
        var providerQuestionId = version.ReadQuestions()[0].FieldId;

        var repo = new InMemoryFormRecordRepository(definition, state, version);
        var catalogRepo = new InMemoryCatalogRepository(catalog, [itemA, itemB, withdrawnItem]);
        var writer = new FormRecordWriter(
            repo,
            catalogRepo,
            new EmptyCatalogReader(),
            new FormRecordNumberIssuer(repo),
            new FormRecordRespondentGuard(new AllowRecordsCreatePermissions(), new ActiveUserStatusReader(),
                new ActiveMemberReader(), new EmptyCompanyMembershipReader()),
            null!,
            null!,
            null!);

        // 1) Si una opción está dada de baja, falla antes de emitir número y no registra ningún FormRecordCatalogField.
        var failed = await writer.WriteAsync(
            new FormRecordWriteRequest(new StructuredRecordCapture(
                "whatsapp:fail-1",
                definition.Id,
                version.Id,
                StructuredRecipient.Member(userId),
                nowUtc,
                [
                    new StructuredCapturedValue(
                        providerQuestionId,
                        Choices: [new StructuredChosenOption(withdrawnItem.Id, withdrawnItem.Text, catalog.Id, withdrawnItem.Code)]),
                ],
                "es-AR")),
            nowUtc,
            Ct);
        Assert.True(failed.IsFailure);
        Assert.Empty(repo.CatalogFields);

        // 2) Dos opciones elegidas en la misma captura sellan los mismos dos campos -> una sola entrada por (FieldId, CatalogFieldId),
        // y el campo vacío («sin_sellar») no se registra porque ninguna opción lo selló.
        var capture1 = new StructuredRecordCapture(
            "whatsapp:ok-1",
            definition.Id,
            version.Id,
            StructuredRecipient.Member(userId),
            nowUtc,
            [
                new StructuredCapturedValue(
                    providerQuestionId,
                    Choices:
                    [
                        new StructuredChosenOption(itemA.Id, itemA.Text, catalog.Id, itemA.Code),
                        new StructuredChosenOption(itemB.Id, itemB.Text, catalog.Id, itemB.Code),
                    ]),
            ],
            "es-AR");

        var first = await writer.WriteAsync(new FormRecordWriteRequest(capture1), nowUtc, Ct);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        Assert.Equal(1, repo.CatalogFieldWriteCalls);
        Assert.Equal(2, repo.CatalogFields.Count);
        Assert.Contains(repo.CatalogFields, f => f.FieldId == providerQuestionId && f.CatalogFieldId == cuitField.Id && f.Key == "cuit" && f.Position == 0);
        Assert.Contains(repo.CatalogFields, f => f.FieldId == providerQuestionId && f.CatalogFieldId == cupoField.Id && f.Key == "cupo" && f.Position == 1);

        // E16: el papel se sella con cada opción elegida, y el de un dato no se escribe.
        Assert.All(repo.Values, value =>
        {
            Assert.Equal([("cuit", FormCatalogFieldRole.Data), ("cupo", FormCatalogFieldRole.Filter)],
                FormSealedChoiceField.ListFromJson(value.ChoiceFields).Select(field => (field.Key, field.Role)));
            Assert.DoesNotContain("\"role\":\"Data\"", value.ChoiceFields, StringComparison.Ordinal);
        });

        // 3) Reintento idempotente con el mismo SourceKey y una segunda captura distinta tampoco duplican filas.
        var retry = await writer.WriteAsync(new FormRecordWriteRequest(capture1), nowUtc, Ct);
        Assert.True(retry.IsSuccess);
        Assert.Equal(1, repo.CatalogFieldWriteCalls);
        Assert.Equal(2, repo.CatalogFields.Count);

        var second = await writer.WriteAsync(new FormRecordWriteRequest(capture1 with { SourceKey = "whatsapp:ok-2" }), nowUtc.AddMinutes(1), Ct);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, repo.CatalogFieldWriteCalls);
        Assert.Equal(2, repo.CatalogFields.Count);
    }

    private static FormDraftQuestion Question(
        Guid fieldId,
        FormQuestionType type,
        string label,
        int? decimals = null,
        Guid? catalogId = null,
        IReadOnlyList<FormDraftChoice>? options = null) =>
        new(
            fieldId,
            type,
            label,
            Help: null,
            Required: false,
            MaxLength: type == FormQuestionType.ShortText ? 80 : type == FormQuestionType.LongText ? 500 : null,
            Decimals: decimals,
            MinSelections: null,
            MaxSelections: null,
            CatalogId: catalogId,
            Presentation: null,
            Options: options ?? []);

    private static string SerializeQuestions(params FormDraftQuestion[] questions) =>
        JsonSerializer.Serialize(questions, JsonOptions);

    private sealed class InMemoryFormRecordRepository(
        FormDefinition definition,
        FormDefinitionState state,
        FormVersion version) : IFormRecordRepository
    {
        private readonly List<FormRecord> _records = [];
        private readonly List<FormRecordValue> _values = [];
        private readonly Dictionary<(Guid DefinitionId, Guid FieldId, Guid CatalogFieldId), FormRecordCatalogField> _catalogFields = [];

        public int CatalogFieldWriteCalls { get; private set; }

        public IReadOnlyList<FormRecordCatalogField> CatalogFields => [.. _catalogFields.Values];

        public IReadOnlyList<FormRecordValue> Values => _values;

        public Task<FormDefinitionState?> LockStateAsync(Guid definitionId, CancellationToken ct) =>
            Task.FromResult<FormDefinitionState?>(definitionId == definition.Id ? state : null);

        public Task<FormRecord?> GetBySourceKeyAsync(string sourceKey, CancellationToken ct) =>
            Task.FromResult(_records.SingleOrDefault(r => r.SourceKey == sourceKey));

        public Task<FormRecord?> FindAsync(Guid recordId, CancellationToken ct) =>
            Task.FromResult(_records.SingleOrDefault(record => record.Id == recordId));

        public Task<FormRecord?> LockAsync(Guid recordId, CancellationToken ct) => FindAsync(recordId, ct);

        public Task SupersedeAsync(FormRecord original, DateTime atUtc, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormRecordValue>> ListValuesByRecordIdAsync(Guid recordId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormRecordValue>>([.. _values.Where(v => v.RecordId == recordId)]);

        public Task<IReadOnlyList<FormRecordRowValue>> ListRowValuesByRecordIdAsync(Guid recordId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormRecordRowValue>>([]);

        public Task<FormVersion?> GetVersionAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult<FormVersion?>(versionId == version.Id ? version : null);

        public Task<FormDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken ct) =>
            Task.FromResult<FormDefinition?>(definitionId == definition.Id ? definition : null);

        public void Add(FormRecord record) => _records.Add(record);

        public void AddValues(IReadOnlyCollection<FormRecordValue> values) => _values.AddRange(values);

        public void AddRowValues(IReadOnlyCollection<FormRecordRowValue> values) => Assert.Empty(values);

        public Task AddCatalogFieldsAsync(IReadOnlyCollection<FormRecordCatalogField> fields, CancellationToken ct)
        {
            CatalogFieldWriteCalls++;
            foreach (var field in fields)
            {
                var key = (field.DefinitionId, field.FieldId, field.CatalogFieldId);
                _catalogFields[key] = field;
            }

            Assert.Equal(
                fields.Count,
                fields.Select(f => (f.DefinitionId, f.FieldId, f.CatalogFieldId)).Distinct().Count());
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryCatalogRepository(FormCatalog catalog, IReadOnlyList<FormCatalogItem> items) : IFormCatalogRepository
    {
        public Task LockAllWithSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<FormCatalog>> ListByIdsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalog>>(catalogIds.Contains(catalog.Id) ? [catalog] : []);

        public Task<IReadOnlyList<FormCatalogItem>> ListItemsAcrossCatalogsAsync(
            IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> itemIds,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalogItem>>(
                catalogIds.Contains(catalog.Id)
                    ? [.. items.Where(i => itemIds.Contains(i.Id))]
                    : []);

        public Task LockAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task LockForDeletionAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task LockWithSourcesAsync(Guid catalogId, IReadOnlyCollection<Guid> requestedSourceIds, CancellationToken ct,
            bool deletingItems = false) => throw new NotSupportedException();
        public Task<FormCatalog?> GetByIdAsync(Guid catalogId, uint expectedVersion, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsByPositionsAsync(Guid catalogId, IReadOnlyCollection<int> positions, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListActiveItemsByFieldValuesAsync(Guid catalogId, string key, IReadOnlyCollection<string> upperValues, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsFieldSourceAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsPersonDataSourceAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListItemsUsedByOptionsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItem>> ListAllItemsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountItemsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int?> FindLastPositionAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(FormCatalog entity) => throw new NotSupportedException();
        public void Add(FormCatalogItem item) => throw new NotSupportedException();
        public void MarkUpdated(FormCatalog entity) => throw new NotSupportedException();
        public void Remove(FormCatalog entity) => throw new NotSupportedException();
        public void Remove(FormCatalogItem item) => throw new NotSupportedException();
    }

    private sealed class EmptyCatalogReader : IFormCatalogReader
    {
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalogOptionRow>>([]);

        public Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCorrectionCatalogOptionRow>> ListCorrectionOptionsAsync(Guid[] catalogIds, Guid[] optionIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionTextRow>> ListOptionTextsByIdsAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogRow>> ListEntryCatalogsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogOptionsRow>> SummarizeEntryCatalogsAsync(
            IReadOnlyCollection<FormEntryCatalogOptionsQuery> queries, CancellationToken ct) => throw new NotSupportedException();

        public Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogLogicRow>> ListLogicReferencesAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormCatalogStoredItemRow>> ListEntryOptionsAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
            string? match, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListMatchingActiveItemBatchAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys, string match, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId, IReadOnlyCollection<string> normalizedTexts, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId, IReadOnlyCollection<string> searches, int perSearch, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class AllowRecordsCreatePermissions : IPermissionService
    {
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(permission == Permissions.Forms.RecordsCreate);

        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ActiveUserStatusReader : IUserStatusReader
    {
        public Task<UserStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<UserStatus?>(UserStatus.Active);

        public Task<IReadOnlyCollection<Guid>> ListActiveAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> ListDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LockForCleanupAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ActiveMemberReader : IMemberReader
    {
        public Task<Guid?> FindUserIdAsync(Guid memberId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, Guid>> ListUserIdsByMemberIdAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MemberPeriodRow>> ListByPeriodIdsAsync(IReadOnlyCollection<Guid> periodIds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Application.Models.Tenancy.MemberSubjectStateRow>> ListSubjectStatesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Application.Models.Tenancy.MemberSubjectStateRow>>([]);

        public Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<MemberRow?>(new MemberRow(Guid.NewGuid(), userId, MemberStatus.Active, UserStatus.Active, "Ana", Guid.CreateVersion7()));

        public Task<IReadOnlyList<MemberRow>> ListCurrentTenantAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class EmptyCompanyMembershipReader : ICompanyMembershipReader
    {
        public Task<IReadOnlyList<UserCompanyRow>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserCompanyRow>>([]);

        public Task<PagedResult<CompanyMemberRow>> ListAsync(Guid companyId, ListCompanyMembersRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CompanyMemberFilterCountsResponse> CountFiltersAsync(Guid companyId, ListCompanyMembersRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListActiveMemberCountsAsync(IReadOnlyCollection<Guid> companyIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PagedResult<CompanyCandidateRow>> ListCandidatesAsync(Guid companyId, ListCompanyCandidatesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
