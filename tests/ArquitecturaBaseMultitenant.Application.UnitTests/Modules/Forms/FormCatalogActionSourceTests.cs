using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// La acción de las opciones de un catálogo (§17 de la E12) resuelve las opciones que nombra el modelo con una sola lectura de sus
/// parecidos, aunque nombre las 500 que admite: una lectura por opción eran 1.500 consultas en un pedido. Desde la E13, cada campo
/// activo del catálogo destino es una columna de la fila, con su tipo y sus reglas, y su valor se lee como lo pide el <c>PUT</c>.
/// </summary>
public sealed class FormCatalogActionSourceTests
{
    private const string Catalog = "Colores";
    private const int Named = FormCatalogLimits.MaxDeleteItems;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("change", 5, false, false, false)]
    [InlineData("change", 6, false, false, true)]
    [InlineData("change", 1, true, false, true)]
    [InlineData("change", 1, false, true, true)]
    [InlineData("remove", 1, false, false, true)]
    public async Task Every_review_checks_publication_removal_and_option_count(string op, int count, bool published,
        bool disable, bool screen)
    {
        var reader = new CatalogReader(Enumerable.Range(1, count)
            .Select(i => new FormCatalogItemCandidateRow(string.Empty, Guid.NewGuid(), $"C{i}", $"Color {i}")).ToArray());
        var source = Source(reader, () => published);
        var options = reader.Items.Select(item => op == "remove" ? (object)new { op, key = item.Code }
            : disable ? new { op, key = item.Code, row = new { active = false } }
            : new { op, key = item.Code, row = new { text = $"Nuevo {item.Code}" } });
        var draft = new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]);
        var resolution = (await source.ResolveAsync(draft, Ct)).Value;
        var review = (await source.ReviewAsync(resolution, Ct)).Value;
        Assert.Equal(screen, resolution.NeedsScreen);
        Assert.Equal(screen, review.NeedsScreen);
        if (!disable && op == "change") Assert.Equal("Color 1", review.Values[0].Before);
        published = true;
        Assert.True((await source.ReviewAsync(resolution, Ct)).Value.NeedsScreen);
    }

    [Fact]
    public async Task Naming_the_most_options_reads_their_candidates_once()
    {
        var reader = new CatalogReader(Enumerable.Range(1, Named + 20)
            .Select(index => new FormCatalogItemCandidateRow(string.Empty, Guid.NewGuid(), $"C{index:D3}", $"Opción {index:D3}")).ToArray());
        var source = Source(reader);
        var options = Enumerable.Range(1, Named).Select(index => new { op = "change", key = $"c{index:D3}", row = new { active = false } });
        var draft = new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        Assert.Equal(1, reader.CandidateReads);
        Assert.Equal(0, reader.ItemPages);
        var ids = resolved.Value.Values.Single().Resolved!.Value.EnumerateArray().Select(op => op.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal(reader.Items.Take(Named).Select(item => item.Id), ids);
    }

    [Fact]
    public async Task A_missing_option_goes_back_to_the_model_and_the_others_use_the_same_read()
    {
        CatalogReader reader = new([new(string.Empty, Guid.NewGuid(), "AZU", "Azul"), new(string.Empty, Guid.NewGuid(), "AZM", "Azul marino")]);
        var source = Source(reader);
        object[] options = [new { op = "change", key = "azul", row = new { detail = "El del cielo" } }, new { op = "remove", key = "Verde" }];
        var draft = new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        // «Verde» no está: la segunda fila vuelve al modelo, y la primera se resolvió con la misma lectura.
        Assert.True(resolved.IsFailure);
        var errors = Assert.IsType<ValidationError>(resolved.Error).Errors;
        Assert.Equal([FormCatalogErrors.ItemNotFoundCode], Assert.Single(errors, error => error.Key == $"{FormCatalogActionSource.OptionsField}[1]").Value);
        Assert.Single(errors);
        Assert.Equal(1, reader.CandidateReads);
    }

    [Fact]
    public async Task The_target_fields_add_a_column_per_active_field_with_its_type_and_its_rules_as_limits()
    {
        var reader = new CatalogReader([], Fields());
        var source = Source(reader);

        var fields = await source.ReadTargetFieldsAsync(FormCatalogActionSource.Actions[0], Catalog, Ct);

        Assert.True(fields.IsSuccess, fields.IsFailure ? fields.Error.Code : null);
        var columns = Assert.Single(fields.Value).ItemFields!;
        // El quitado no es columna; el campo guardado con clave «active» va como «field_active» sin chocar con el estado (KAN-176).
        Assert.Equal(["code", "text", "detail", "active", "cuit", "nota", "plazo", "peso", "alta", "iva", "zona", "field_active"],
            columns.Select(column => column.Name));
        Assert.Single(columns, column => column.Name == "active");
        var byName = columns.Skip(4).ToDictionary(column => column.Name);
        Assert.Equal((AssistantActionFieldType.Text, (int?)13, false), (byName["cuit"].Type, byName["cuit"].MaxLength, byName["cuit"].Required));
        Assert.Equal((AssistantActionFieldType.Text, (int?)FormsTextLimits.FieldTextLength), (byName["nota"].Type, byName["nota"].MaxLength));
        Assert.Equal((AssistantActionFieldType.WholeNumber, (decimal?)0m, (decimal?)90m), (byName["plazo"].Type, byName["plazo"].Minimum, byName["plazo"].Maximum));
        Assert.Equal((AssistantActionFieldType.DecimalNumber, (decimal?)0.5m, (decimal?)null), (byName["peso"].Type, byName["peso"].Minimum, byName["peso"].Maximum));
        // Una fecha no lleva límites: el contrato de la acción solo tiene mínimo y máximo numéricos.
        Assert.Equal((AssistantActionFieldType.Date, (decimal?)null, (decimal?)null), (byName["alta"].Type, byName["alta"].Minimum, byName["alta"].Maximum));
        Assert.Equal(AssistantActionFieldType.Boolean, byName["iva"].Type);
        Assert.Equal(AssistantActionFieldType.Record, byName["zona"].Type);
        Assert.Equal(AssistantActionFieldType.Boolean, byName["field_active"].Type);
        Assert.All(byName.Values, column => Assert.False(column.Required));
    }

    [Fact]
    public async Task An_existing_active_field_reaches_resolve_validate_and_review_without_colliding_with_status()
    {
        FormCatalogField[] fields =
        [
            new(Guid.NewGuid(), "active", "Active", FormCatalogFieldType.YesNo, null, Required: true, Unique: false, null, null, null, 0, true),
            new(Guid.NewGuid(), "field_active", "Campo auxiliar", FormCatalogFieldType.Text, null, false, false, 20, null, null, 1, true),
        ];
        var reader = new CatalogReader([], fields);
        var source = Source(reader);

        // Si ya existe un campo con clave «field_active», el de clave «active» toma «field_active_2» sin pisarlo.
        var targetFields = await source.ReadTargetFieldsAsync(FormCatalogActionSource.Actions[0], Catalog, Ct);
        Assert.True(targetFields.IsSuccess);
        Assert.Equal(["code", "text", "detail", "active", "field_active_2", "field_active"],
            Assert.Single(targetFields.Value).ItemFields!.Select(column => column.Name));

        object[] options = [new { op = "add", row = new Dictionary<string, object?>
        {
            ["code"] = "AC1", ["text"] = "Acme Norte", ["active"] = true, ["field_active_2"] = false, ["field_active"] = "nota",
        } }];
        var resolved = await source.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]), Ct);
        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);

        var validated = await source.ValidateAsync(resolved.Value, Ct);
        Assert.True(validated.IsSuccess, validated.IsFailure ? validated.Error.Code : null);

        var review = await source.ReviewAsync(resolved.Value, Ct);
        Assert.True(review.IsSuccess, review.IsFailure ? review.Error.Code : null);
        var row = Assert.Single(review.Value.Values).Value.GetProperty("row");
        Assert.True(row.GetProperty("active").GetBoolean());
        Assert.False(row.GetProperty("field_active_2").GetBoolean());
        Assert.Equal("nota", row.GetProperty("field_active").GetString());

        // Si falta el campo obligatorio «active», el error señala su columna mapeada («field_active_2»), no el estado.
        object[] missingRequired = [new { op = "add", row = new Dictionary<string, object?> { ["code"] = "AC2", ["text"] = "Sin valor", ["active"] = true } }];
        var missingResolved = await source.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(missingRequired))]), Ct);
        Assert.True(missingResolved.IsSuccess);
        var missingValidation = await source.ValidateAsync(missingResolved.Value, Ct);
        Assert.Equal([FormCatalogErrors.FieldValueRequiredCode],
            Assert.IsType<ValidationError>(missingValidation.Error).Errors[$"{FormCatalogActionSource.OptionsField}[0].field_active_2"]);
    }

    [Fact]
    public async Task A_row_reads_each_field_by_its_key_as_the_route_takes_it_and_names_the_source_option_by_its_text()
    {
        var reader = new CatalogReader([], Fields());
        var source = Source(reader);
        object[] options = [new { op = "add", row = new Dictionary<string, object?>
        {
            ["code"] = "NUE", ["text"] = "Nuevo", ["cuit"] = null, ["plazo"] = 30, ["peso"] = 2.5m, ["alta"] = "2026-12-01", ["iva"] = true,
            ["zona"] = "norte",
        } }];
        var draft = new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? string.Join(", ", ((ValidationError)resolved.Error).Errors.Keys) : null);
        var fields = resolved.Value.Values.Single().Resolved!.Value[0].GetProperty("row").GetProperty("fields");
        Assert.Equal(JsonValueKind.Null, fields.GetProperty("cuit").ValueKind);
        Assert.Equal("30", fields.GetProperty("plazo").GetString());
        Assert.Equal("2.5", fields.GetProperty("peso").GetString());
        Assert.Equal("2026-12-01", fields.GetProperty("alta").GetString());
        Assert.True(fields.GetProperty("iva").GetBoolean());
        // La opción de la fuente, por su identidad: el modelo la nombró por su texto, en una sola lectura de la fuente.
        Assert.Equal(North.ToString("D"), fields.GetProperty("zona").GetString());
        Assert.Equal(1, reader.CandidateReads);
    }

    [Fact]
    public async Task A_value_outside_its_rules_or_a_source_option_that_is_not_there_goes_back_to_the_model_with_its_path()
    {
        var reader = new CatalogReader([], Fields());
        var source = Source(reader);
        object[] options =
        [
            new { op = "add", row = new Dictionary<string, object?>
            {
                ["code"] = "NUE", ["text"] = "Nuevo", ["plazo"] = 120, ["cuit"] = new string('9', 14), ["alta"] = "01/12/2026", ["viejo"] = "Algo",
            } },
            new { op = "add", row = new Dictionary<string, object?> { ["code"] = "OTR", ["text"] = "Otro", ["zona"] = "Oeste" } },
        ];
        var draft = new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(options))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        var errors = Assert.IsType<ValidationError>(resolved.Error).Errors;
        foreach (var key in new[] { "plazo", "cuit", "alta" })
            Assert.Equal([FormCatalogErrors.FieldValueInvalidCode], errors[$"{FormCatalogActionSource.OptionsField}[0].{key}"]);
        // Un campo quitado no es una columna del editor.
        Assert.Equal([ValidationError.ErrorCode], errors[$"{FormCatalogActionSource.OptionsField}[0]"]);
        Assert.Equal([FormCatalogErrors.FieldValueInvalidCode], errors[$"{FormCatalogActionSource.OptionsField}[1].zona"]);
    }

    [Fact]
    public async Task Validate_applies_the_same_capacity_and_duplicate_code_rules_as_the_route()
    {
        var existingId = Guid.CreateVersion7();
        var reader = new CatalogReader([new(string.Empty, existingId, "AZU", "Azul")], totalItems: FormCatalogLimits.MaxItems);
        var source = Source(reader);

        // Con 10.000 opciones guardadas, agregar una sin borrar ninguna excede el tope.
        object[] overLimit = [new { op = "add", row = new { code = "NUE", text = "Nuevo" } }];
        var overResolution = await source.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(overLimit))]), Ct);
        Assert.True(overResolution.IsSuccess);
        var overValidation = await source.ValidateAsync(overResolution.Value, Ct);
        var overErrors = Assert.IsType<ValidationError>(overValidation.Error).Errors;
        Assert.Equal([FormCatalogErrors.TooManyItemsCode], overErrors[FormCatalogActionSource.OptionsField]);

        // Con margen de capacidad, repetir un código existente se rechaza; borrar la opción que lo tenía lo libera.
        var roomyReader = new CatalogReader([new(string.Empty, existingId, "AZU", "Azul")]);
        var roomySource = Source(roomyReader);

        object[] duplicate = [new { op = "add", row = new { code = "azu", text = "Otro azul" } }];
        var dupResolution = await roomySource.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(duplicate))]), Ct);
        Assert.True(dupResolution.IsSuccess);
        var dupValidation = await roomySource.ValidateAsync(dupResolution.Value, Ct);
        var dupErrors = Assert.IsType<ValidationError>(dupValidation.Error).Errors;
        Assert.Equal([FormCatalogErrors.DuplicateCodeCode], dupErrors[$"{FormCatalogActionSource.OptionsField}[0].{FormCatalogActionSource.CodeField}"]);

        object[] released = [new { op = "remove", key = "AZU" }, new { op = "add", row = new { code = "azu", text = "Reemplazo" } }];
        var releasedResolution = await roomySource.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
            [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(released))]), Ct);
        Assert.True(releasedResolution.IsSuccess);
        var releasedValidation = await roomySource.ValidateAsync(releasedResolution.Value, Ct);
        Assert.True(releasedValidation.IsSuccess, releasedValidation.IsFailure ? releasedValidation.Error.Code : null);
    }

    [Fact]
    public async Task Validate_rejects_empty_or_whitespace_values_on_required_text_fields_for_active_options()
    {
        var existingId = Guid.CreateVersion7();
        FormCatalogField[] requiredFields =
        [
            new(Guid.NewGuid(), "cuit", "CUIT", FormCatalogFieldType.Text, null, Required: true, Unique: false, 13, null, null, 0, true),
        ];
        var reader = new CatalogReader([new(string.Empty, existingId, "AZU", "Azul")], requiredFields,
            storedFields: new Dictionary<Guid, string> { [existingId] = """{"cuit":"20-1"}""" });
        var source = Source(reader);

        async Task<Result> ValidateProposalAsync(params object[] proposedOptions)
        {
            var resolved = await source.ResolveAsync(new AssistantActionDraft(FormCatalogActionSource.Actions[0], Catalog,
                [new(FormCatalogActionSource.OptionsField, JsonSerializer.SerializeToElement(proposedOptions))]), Ct);
            Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
            return await source.ValidateAsync(resolved.Value, Ct);
        }

        var emptyAdded = await ValidateProposalAsync(
            new { op = "add", row = new Dictionary<string, object?> { ["code"] = "NUE", ["text"] = "Nuevo", ["cuit"] = "" } });
        Assert.Equal([FormCatalogErrors.FieldValueRequiredCode],
            Assert.IsType<ValidationError>(emptyAdded.Error).Errors[$"{FormCatalogActionSource.OptionsField}[0].cuit"]);

        var whitespaceChanged = await ValidateProposalAsync(
            new { op = "change", key = "AZU", row = new Dictionary<string, object?> { ["cuit"] = "   " } });
        Assert.Equal([FormCatalogErrors.FieldValueRequiredCode],
            Assert.IsType<ValidationError>(whitespaceChanged.Error).Errors[$"{FormCatalogActionSource.OptionsField}[0].cuit"]);

        var inactiveAdded = await ValidateProposalAsync(
            new { op = "add", row = new Dictionary<string, object?> { ["code"] = "BAJ", ["text"] = "Inactivo", ["active"] = false, ["cuit"] = "" } });
        Assert.True(inactiveAdded.IsSuccess, inactiveAdded.IsFailure ? inactiveAdded.Error.Code : null);
    }

    private static readonly Guid Zones = Guid.NewGuid();
    private static readonly Guid North = Guid.NewGuid();

    /// <summary>Un campo de cada tipo, uno quitado y uno con la clave de la columna fija del estado.</summary>
    private static FormCatalogField[] Fields() =>
    [
        new(Guid.NewGuid(), "cuit", "CUIT", FormCatalogFieldType.Text, null, false, true, 13, null, null, 0, true),
        new(Guid.NewGuid(), "nota", "Nota", FormCatalogFieldType.Text, null, false, false, null, null, null, 1, true),
        new(Guid.NewGuid(), "viejo", "Viejo", FormCatalogFieldType.Text, null, false, false, null, null, null, 2, false),
        new(Guid.NewGuid(), "plazo", "Plazo", FormCatalogFieldType.WholeNumber, null, false, false, null, "0", "90", 3, true),
        new(Guid.NewGuid(), "peso", "Peso", FormCatalogFieldType.DecimalNumber, null, false, false, null, "0.5", null, 4, true),
        new(Guid.NewGuid(), "alta", "Alta", FormCatalogFieldType.Date, null, false, false, null, "2026-01-01", "2026-12-31", 5, true),
        new(Guid.NewGuid(), "iva", "IVA", FormCatalogFieldType.YesNo, null, false, false, null, null, null, 6, true),
        new(Guid.NewGuid(), "zona", "Zona", FormCatalogFieldType.Catalog, Zones, false, false, null, null, null, 7, true),
        new(Guid.NewGuid(), "active", "Activo", FormCatalogFieldType.YesNo, null, false, false, null, null, null, 8, true),
    ];

    private static FormCatalogActionSource Source(CatalogReader reader, Func<bool>? published = null) =>
        new(reader, [], new FormCatalogFieldOptionPolicy(reader), InterfaceStub.Of<IFormReader>(new()
        {
            [nameof(IFormReader.IsCatalogPublishedAsync)] = _ => Task.FromResult(published?.Invoke() ?? false),
        }));

    private sealed class CatalogReader(IReadOnlyList<FormCatalogItemCandidateRow> items, IReadOnlyList<FormCatalogField>? fields = null,
        int? totalItems = null, IReadOnlyDictionary<Guid, string>? storedFields = null)
        : IFormCatalogReader
    {
        // «Zonas», la fuente del campo «zona».
        private static readonly FormCatalogItemCandidateRow[] ZoneItems =
            [new(string.Empty, North, "N", "Norte"), new(string.Empty, Guid.NewGuid(), "S", "Sur")];

        private readonly FormCatalogStoredRow _catalog = new(Guid.NewGuid(), Catalog, null, FormCatalogSource.Manual, FormCatalogValueType.Text,
            null, IsActive: true, totalItems ?? items.Count, totalItems ?? items.Count, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc), null, 7);

        internal IReadOnlyList<FormCatalogItemCandidateRow> Items => items;

        internal int CandidateReads { get; private set; }

        internal int ItemPages { get; private set; }

        public Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable,
            CancellationToken ct) =>
            Task.FromResult(new PagedResult<FormCatalogStoredRow>([_catalog], 1, request.PageSize, 1));

        public Task<IReadOnlyList<FormCorrectionCatalogOptionRow>> ListCorrectionOptionsAsync(Guid[] catalogIds, Guid[] optionIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionTextRow>> ListOptionTextsByIdsAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogRow>> ListEntryCatalogsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormEntryCatalogOptionsRow>> SummarizeEntryCatalogsAsync(
            IReadOnlyCollection<FormEntryCatalogOptionsQuery> queries, CancellationToken ct) => throw new NotSupportedException();

        public Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult<FormCatalogStoredRow?>(catalogId == _catalog.Id ? _catalog : null);

        public Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request, CancellationToken ct)
        {
            ItemPages++;
            FormCatalogItemRow[] found = [.. Matching(items, request.Search!).Take(request.PageSize)
                .Select(item => new FormCatalogItemRow(item.Id, item.Code, item.Text, null, null, 0, true, false, FormCatalogItemRow.NoFields, null))];
            return Task.FromResult(new PagedResult<FormCatalogItemRow>(found, 1, request.PageSize, found.Length));
        }

        public Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId, IReadOnlyCollection<string> searches,
            int perSearch, CancellationToken ct)
        {
            CandidateReads++;
            var pool = catalogId == Zones ? ZoneItems : items;
            return Task.FromResult<IReadOnlyList<FormCatalogItemCandidateRow>>([.. searches.Distinct(StringComparer.Ordinal)
                .SelectMany(search => Matching(pool, search).Take(perSearch).Select(item => item with { Search = search }))]);
        }

        public Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct) => throw new NotSupportedException();

        public Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct) =>
            Task.FromResult<FormCatalogPresentationRow?>(catalogId == _catalog.Id ? new(FormCatalogField.ToJson(fields ?? []), "{}") : null);

        public Task<PagedResult<FormCatalogStoredItemRow>> ListEntryOptionsAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
            string? match, PagedRequest page, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListMatchingActiveItemBatchAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys, string match, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId,
            IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogLogicRow>> ListLogicReferencesAsync(IReadOnlyCollection<Guid> catalogIds,
            IReadOnlyCollection<Guid> optionIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalogStoredItemRow>>([.. items.Select((item, index) => (item, index))
                .Where(entry => itemIds.Contains(entry.item.Id))
                .Select(entry => new FormCatalogStoredItemRow(entry.item.Id, entry.item.Code, FormCatalogItem.NormalizeCode(entry.item.Code),
                    entry.item.Text, null, null, entry.index, true,
                    storedFields?.GetValueOrDefault(entry.item.Id) ?? "{}"))]);

        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId, IReadOnlyCollection<string> normalizedTexts,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FormCatalogStoredItemRow>>([.. items.Select((item, index) => (item, index))
                .Where(entry => normalizedCodes.Contains(FormCatalogItem.NormalizeCode(entry.item.Code)))
                .Select(entry => new FormCatalogStoredItemRow(entry.item.Id, entry.item.Code, FormCatalogItem.NormalizeCode(entry.item.Code),
                    entry.item.Text, null, null, entry.index, true))]);

        private static IEnumerable<FormCatalogItemCandidateRow> Matching(IEnumerable<FormCatalogItemCandidateRow> pool, string search) => pool.Where(item =>
            CultureInfo.InvariantCulture.CompareInfo.IndexOf(item.Code, search, CompareOptions.IgnoreCase) >= 0
            || CultureInfo.InvariantCulture.CompareInfo.IndexOf(item.Text, search, CompareOptions.IgnoreCase) >= 0);
    }
}
