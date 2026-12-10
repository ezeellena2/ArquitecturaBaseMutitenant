using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E14 (B10, §6.8 y §7): lectura en lote de <see cref="FormRecordSource"/> con y sin <c>formrecords.read</c>, sin N+1 y formateando
/// valores según la cultura de quien consulta.
/// </summary>
public sealed class FormRecordSourceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Empty_ids_return_empty_without_hitting_persistence()
    {
        var reader = new CountingFormReader([]);
        var source = CreateSource(reader, canReadRecords: true);

        var cards = await source.ReadAsync([], "es-AR", Ct);

        Assert.Empty(cards);
        Assert.Equal(0, reader.RecordBatchCalls);
        Assert.Equal(0, reader.CatalogNameCalls);
    }

    [Fact]
    public async Task Without_records_read_permission_returns_only_display_number_and_null_values()
    {
        var recordId = Guid.NewGuid();
        var reader = new CountingFormReader([BuildRichSnapshot(recordId, number: 7, catalogId: Guid.NewGuid())]);
        var source = CreateSource(reader, canReadRecords: false);

        var card = Assert.Single(await source.ReadAsync([recordId], "es-AR", Ct));

        Assert.Equal(recordId, card.RecordId);
        Assert.Equal("VIS-000007", card.DisplayNumber);
        Assert.Equal("Visita a cliente", card.FormName);
        Assert.Equal(2, card.VersionNumber);
        Assert.False(card.CanReadValues);
        Assert.Null(card.Values);
        Assert.Null(card.DefinitionId);
        Assert.Null(card.Files);
        Assert.Empty(reader.FileBatchIds);
        Assert.Equal(1, reader.RecordBatchCalls);
        Assert.Equal(0, reader.CatalogNameCalls);
    }

    [Fact]
    public async Task With_records_read_permission_formats_batch_in_viewer_culture_without_n_plus_one()
    {
        var catalogId = Guid.NewGuid();
        var record1 = Guid.NewGuid();
        var record2 = Guid.NewGuid();
        var reader = new CountingFormReader(
            [
                BuildRichSnapshot(record1, number: 12, catalogId),
                BuildRichSnapshot(record2, number: 13, catalogId),
            ],
            new Dictionary<Guid, string> { [catalogId] = "Motivos vigentes" });
        var photo = JsonSerializer.Deserialize<FormDraftQuestion[]>(reader.QuestionsFor(record1), JsonOptions)![7].FieldId;
        var file = new FormRecordFileRow(record1, photo, 0, Guid.NewGuid(), "evidence.jpg", "image/jpeg", 42, true);
        reader.Files.Add(file);
        var source = CreateSource(reader, canReadRecords: true);

        var spanishCards = await source.ReadAsync([record1, record2], "es-AR", Ct);
        Assert.Equal(2, spanishCards.Count);
        Assert.Equal(1, reader.RecordBatchCalls);
        Assert.Equal(1, reader.CatalogNameCalls);

        var firstEs = spanishCards[0];
        Assert.True(firstEs.CanReadValues);
        Assert.NotNull(firstEs.DefinitionId);
        Assert.Equal(file.FileId, Assert.Single(firstEs.Files!).Id);
        Assert.Empty(spanishCards[1].Files!);
        Assert.Equal(new[] { record1, record2 }, Assert.Single(reader.FileBatchIds));
        Assert.Equal("VIS-000012", firstEs.DisplayNumber);
        Assert.NotNull(firstEs.Values);
        Assert.Equal(9, firstEs.Values!.Count);
        Assert.Equal(StructuredQuestionType.Photo, firstEs.Values[7].Type);
        Assert.Equal(StructuredQuestionType.Document, firstEs.Values[8].Type);
        Assert.Null(firstEs.Values[7].Value);
        Assert.Equal("Ferretería Sur", firstEs.Values[0].Value);
        Assert.Null(firstEs.Values[1].Value);
        Assert.Equal("1.250,25", firstEs.Values[2].Value);
        Assert.Equal("2026-09-26", firstEs.Values[3].Value);
        Assert.Equal("Sí", firstEs.Values[4].Value);
        Assert.Equal("Seguimiento", firstEs.Values[5].Value);
        Assert.Equal("Motivos vigentes", firstEs.Values[5].CatalogName);
        Assert.Equal("SEG", firstEs.Values[5].Code);
        Assert.Equal("Con prioridad", firstEs.Values[5].Detail);
        Assert.Equal(["Ruido", "Frío"], firstEs.Values[6].Values);
        Assert.Equal(StructuredQuestionType.MultiChoice, firstEs.Values[6].Type);

        var englishCards = await source.ReadAsync([record1], "en-US", Ct);
        var firstEn = Assert.Single(englishCards);
        Assert.Equal("1,250.25", firstEn.Values![2].Value);
        Assert.Equal("2026-09-26", firstEn.Values[3].Value);
        Assert.Equal("Yes", firstEn.Values[4].Value);

        var beforeDisabling = reader.FileBatchIds.Count;
        var withoutForms = CreateSource(reader, canReadRecords: true, formsEnabled: false);
        var historical = Assert.Single(await withoutForms.ReadAsync([record1], "es-AR", Ct));
        Assert.True(historical.CanReadValues);
        Assert.Null(historical.DefinitionId);
        Assert.Null(historical.Files);
        Assert.DoesNotContain(historical.Values!, value => StructuredAnswerRules.IsFileType(value.Type));
        Assert.Equal("Ferretería Sur", historical.Values![0].Value);
        Assert.Equal(beforeDisabling, reader.FileBatchIds.Count);
    }

    [Fact]
    public async Task Rows_preserve_empty_positions_and_order_and_calculations_use_stored_currency()
    {
        var record = Guid.CreateVersion7();
        var catalogId = Guid.CreateVersion7();
        var block = CardQuestion(FormQuestionType.Rows, "Productos") with { Rows = new(0, 4) };
        var text = CardQuestion(FormQuestionType.ShortText, "Nombre") with { RowsOf = block.FieldId };
        var choice = CardQuestion(FormQuestionType.Choice, "Persona") with { RowsOf = block.FieldId, CatalogId = catalogId };
        var itemCalculation = CardQuestion(FormQuestionType.Calculation, "Importe") with
        {
            RowsOf = block.FieldId,
            Calculation = new([new(FormFormulaTokenKind.Number, Number: 10)], Currency: null, Decimals: 2),
        };
        var total = CardQuestion(FormQuestionType.Calculation, "Total") with
        {
            Calculation = new([new(FormFormulaTokenKind.Number, Number: 20)], Currency: "USD", Decimals: 2),
        };
        var hidden = CardQuestion(FormQuestionType.ShortText, "Oculta");
        FormDraftQuestion[] questions = [block, text, choice, itemCalculation, total, hidden];
        var snapshot = BuildRichSnapshot(record, number: 3, catalogId) with
        {
            QuestionsJson = JsonSerializer.Serialize(questions, JsonOptions),
            Values = [Value(block, amount: 3m), Value(total, amount: 1234.50m) with { Currency = "USD" }],
            HiddenFieldIds = [hidden.FieldId],
            ItemValues =
            [
                new(block.FieldId, 0, Value(itemCalculation, amount: 2.5m)),
                new(block.FieldId, 0, Value(text, input: "Martillo")),
                new(block.FieldId, 1, Value(choice) with { ChoiceId = Guid.CreateVersion7(), ChoiceLabel = null, CatalogId = catalogId }),
                new(block.FieldId, 2, Value(text, input: "Pinza")),
            ],
        };
        var reader = new CountingFormReader([snapshot]);
        var card = Assert.Single(await CreateSource(reader, canReadRecords: true).ReadAsync([record], "es-AR", Ct));
        var publicCard = Assert.Single(await CreateSource(reader, canReadRecords: false).ReadAsync([record], "es-AR", Ct));

        Assert.Collection(card.Values!,
            rows =>
            {
                Assert.Equal(StructuredQuestionType.Rows, rows.Type);
                Assert.Equal(["Martillo · 2,50", "", "Pinza"], rows.Values);
            },
            calculation =>
            {
                Assert.Equal(StructuredQuestionType.Calculation, calculation.Type);
                Assert.Contains("1.234,50", calculation.Value, StringComparison.Ordinal);
                Assert.Contains("US$", calculation.Value, StringComparison.Ordinal);
            });
        Assert.Equal("VIS-000003", publicCard.DisplayNumber);
        Assert.False(publicCard.CanReadValues);
        Assert.Null(publicCard.Values);
        Assert.Equal(1, reader.CatalogNameCalls);
        return;

        FormStoredRecordValueRow Value(FormDraftQuestion question, string? input = null, decimal? amount = null) =>
            new(record, question.FieldId, 0, question.Type, input, amount, null, null, null, null, null, null, null, null);
    }

    private static FormDraftQuestion CardQuestion(FormQuestionType type, string label) =>
        new(Guid.CreateVersion7(), type, label, null, false, null, null, null, null, null, null, []);

    private static FormRecordSource CreateSource(CountingFormReader reader, bool canReadRecords, bool formsEnabled = true)
    {
        var catalog = new JsonReferenceDataCatalog();
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-03T15:00:00Z", CultureInfo.InvariantCulture));
        var formatter = new DisplayFormatter(
            catalog,
            catalog,
            catalog,
            catalog,
            catalog,
            new LibPhoneNumberDisplayFormatter(),
            new TimeZoneService(clock),
            clock);
        var valuesPolicy = new FormCatalogFieldValuePolicy(formatter);
        var cardBuilder = new FormRecordCardBuilder(reader, valuesPolicy, formatter);
        var userId = Guid.NewGuid();
        return new FormRecordSource(reader, reader, cardBuilder, new StubUser(userId), new StubPermissions(userId, canReadRecords),
            new StubFeatures(formsEnabled));
    }

    private sealed class StubFeatures(bool formsEnabled) : IFeatureService
    {
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) => Task.FromResult(formsEnabled && key == "forms");
        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(formsEnabled ? ["forms"] : []);
    }

    private static FormStoredRecordSnapshotRow BuildRichSnapshot(Guid recordId, int number, Guid catalogId)
    {
        var qText = Guid.NewGuid();
        var qLong = Guid.NewGuid();
        var qNum = Guid.NewGuid();
        var qDate = Guid.NewGuid();
        var qYesNo = Guid.NewGuid();
        var qChoice = Guid.NewGuid();
        var qMulti = Guid.NewGuid();
        var qPhoto = Guid.NewGuid();
        var qDocument = Guid.NewGuid();
        var c1 = Guid.NewGuid();
        var c2 = Guid.NewGuid();

        FormDraftQuestion[] questions =
        [
            new(qText, FormQuestionType.ShortText, "Cliente", Help: null, Required: true, MaxLength: 80, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qLong, FormQuestionType.LongText, "Observaciones", Help: null, Required: false, MaxLength: 500, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qNum, FormQuestionType.Number, "Importe", Help: null, Required: true, MaxLength: null, Decimals: 2, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qDate, FormQuestionType.Date, "Fecha", Help: null, Required: true, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qYesNo, FormQuestionType.YesNo, "¿Conforme?", Help: null, Required: true, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qChoice, FormQuestionType.Choice, "Motivo", Help: null, Required: true, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: catalogId, Presentation: null, Options: []),
            new(qMulti, FormQuestionType.MultiChoice, "Fallas", Help: null, Required: true, MaxLength: null, Decimals: null, MinSelections: 1, MaxSelections: 3, CatalogId: null, Presentation: null, Options: [new(c1, "Frío"), new(c2, "Ruido")]),
            new(qPhoto, FormQuestionType.Photo, "Foto", Help: null, Required: false, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
            new(qDocument, FormQuestionType.Document, "Documento", Help: null, Required: false, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null, CatalogId: null, Presentation: null, Options: []),
        ];

        FormStoredRecordValueRow[] values =
        [
            new(recordId, qText, 0, FormQuestionType.ShortText, "Ferretería Sur", null, null, null, null, null, null, null, null, null),
            new(recordId, qNum, 0, FormQuestionType.Number, null, 1250.25m, null, null, null, null, null, null, null, null),
            new(recordId, qDate, 0, FormQuestionType.Date, null, null, new DateOnly(2026, 9, 26), null, null, null, null, null, null, null),
            new(recordId, qYesNo, 0, FormQuestionType.YesNo, null, null, null, true, null, null, null, null, null, null),
            new(recordId, qChoice, 0, FormQuestionType.Choice, null, null, null, null, Guid.NewGuid(), "Seguimiento", catalogId, "SEG", "Con prioridad", null),
            new(recordId, qMulti, 0, FormQuestionType.MultiChoice, null, null, null, null, c2, "Ruido", null, null, null, null),
            new(recordId, qMulti, 1, FormQuestionType.MultiChoice, null, null, null, null, c1, "Frío", null, null, null, null),
        ];

        return new FormStoredRecordSnapshotRow(
            recordId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            VersionNumber: 2,
            Prefix: "VIS",
            FormName: "Visita a cliente",
            Number: number,
            SourceKey: $"whatsapp:{Guid.NewGuid():D}",
            RespondentKind: FormRespondentKind.Contact,
            RespondentUserId: null,
            RespondentContactId: Guid.NewGuid(),
            QuestionsJson: JsonSerializer.Serialize(questions, JsonOptions),
            Values: values);
    }

    private sealed class StubUser(Guid userId) : ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Business;
    }

    private sealed class StubPermissions(Guid allowedUserId, bool canReadRecords) : IPermissionService
    {
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(canReadRecords && userId == allowedUserId && permission == Permissions.Forms.RecordsRead);

        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CountingFormReader(
        IReadOnlyList<FormStoredRecordSnapshotRow> snapshots,
        IReadOnlyDictionary<Guid, string>? catalogNames = null) : IFormReader, IFormRecordCardFileReader
    {
        public int RecordBatchCalls { get; private set; }
        public List<Guid[]> FileBatchIds { get; } = [];
        public List<FormRecordFileRow> Files { get; } = [];

        public string QuestionsFor(Guid recordId) => snapshots.Single(row => row.RecordId == recordId).QuestionsJson;

        public Task<IReadOnlyList<FormRecordFileRow>> ListCardFilesAsync(Guid[] recordIds, CancellationToken ct)
        {
            FileBatchIds.Add(recordIds);
            return Task.FromResult<IReadOnlyList<FormRecordFileRow>>([.. Files.Where(file => recordIds.Contains(file.RecordId))]);
        }
        public int CatalogNameCalls { get; private set; }

        public Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
        {
            RecordBatchCalls++;
            var requested = recordIds.ToHashSet();
            return Task.FromResult<IReadOnlyList<FormStoredRecordSnapshotRow>>([.. snapshots.Where(s => requested.Contains(s.RecordId))]);
        }

        public Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct)
        {
            CatalogNameCalls++;
            return Task.FromResult(catalogNames ?? new Dictionary<Guid, string>());
        }

        public Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();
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
        public Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(Guid? formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) => throw new NotSupportedException();
        public Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct) => throw new NotSupportedException();
    }
}
