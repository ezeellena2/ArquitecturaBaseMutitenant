using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// La acción de las opciones de un catálogo a mano (ADR 0068, «Consecuencias»; §17 de la E12): declarada una vez por tipo, con
/// los campos que salen del catálogo destino (<see cref="AssistantActionDefinition.FieldsFromTarget"/>). Solo lee, con el lector
/// de catálogos, y valida armando el mismo pedido que guarda el editor (<c>PUT</c>), con su validador y las reglas de cada opción.
/// <list type="bullet">
/// <item>El destino es un catálogo a mano por su nombre; con varios parecidos vuelve al modelo con
/// <see cref="FormCatalogErrors.AmbiguousCode"/>, y uno dado de baja, que el editor no deja cambiar, con su código.</item>
/// <item>Las opciones son un <c>Items</c> con clave <c>code</c>: sumar, cambiar y quitar, como en el editor. Una opción guardada
/// la nombra el modelo por su código o su texto, y la resuelve el lector con su búsqueda; su id nunca va al proveedor.</item>
/// <item>Quitar la marca para borrar al guardar, como la pantalla; si algo la usa, lo dice la ruta (<c>ItemInUse</c>). No
/// propone el orden ni importar.</item>
/// <item>Cada campo activo del catálogo (E13) es una columna más de la fila, con su clave como nombre, su tipo de la lista cerrada y
/// sus reglas como límites; ninguno es obligatorio en la propuesta. Su valor se guarda como lo pide el <c>PUT</c> (un número como
/// texto, la fecha ISO, sí/no y la identidad de la opción de la fuente, que el modelo nombra por su código o su texto), y
/// <c>null</c> lo limpia. Un campo ya guardado cuya clave coincide con una columna fija (como <c>active</c>) va con su nombre sin
/// colisión (<c>field_active</c>, KAN-176) en lugar de descartarse.</item>
/// </list>
/// Elegir por nombre y leer una fila es de <see cref="AssistantActionInputs"/>, igual para todas las fuentes.
/// </summary>
internal sealed class FormCatalogActionSource(
    IFormCatalogReader catalogs,
    IEnumerable<IValidator<UpdateFormCatalogRequest>> updateValidators,
    FormCatalogFieldOptionPolicy fieldOptions, IFormReader forms) : IAssistantActionSaveSource
{
    internal const string OptionsField = "options";
    internal const string CodeField = "code";
    internal const string TextField = "text";
    internal const string DetailField = "detail";
    internal const string ActiveField = "active";
    internal const string ValueField = "value";

    private const string TargetPath = "target";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Las columnas fijas de la fila: un campo ya guardado con una de estas claves se mapea sin colisión (<c>field_*</c>, KAN-176).</summary>
    private static readonly HashSet<string> FixedColumns = new([CodeField, TextField, DetailField, ActiveField, ValueField], StringComparer.Ordinal);
    private const string CollisionPrefix = "field_";

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = "catalogoptions.edit",
            HasView = true,
            Version = 1,
            Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.CatalogsManage),
            Module = "forms",
            SaveRoute = "PUT api/organization/forms/catalogs/{id}",
            Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.forms.catalogs.detail",
            Target = new("GET api/organization/forms/catalogs/{id}"),
            FieldsFromTarget = true,
            DynamicItemsField = new() { Name = OptionsField, Type = AssistantActionFieldType.Items, Required = true, MaxItems = FormCatalogLimits.MaxDeleteItems },
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    // Sus textos (Action.catalogoptions.edit@1.*) son del módulo y se van con él.
    public ResourceManager Texts => FormsTexts.ResourceManager;

    // Ningún campo es un Choice ni un Choices: las opciones se nombran como texto.
    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(Invalid(request.Field, ValidationError.ErrorCode)));
    }

    /// <summary>
    /// Las columnas del editor para ese catálogo: Código, Texto, Detalle, Estado, en uno tipado el Valor de su tipo y, desde la E13,
    /// una por cada campo activo, en su orden.
    /// </summary>
    public async Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken)
    {
        // Una vista pide los del catálogo que ya resolvió, por su identificador.
        if (Guid.TryParse(target, out var id) && await FindTargetAsync(id, cancellationToken) is { } chosen)
            return Result.Success<IReadOnlyList<AssistantActionField>>(FieldsOf(chosen.ValueType, await TargetFieldsAsync(id, cancellationToken)));
        var found = await MatchTargetAsync(target, cancellationToken);
        if (found.IsFailure) return found.Error;
        var fields = await TargetFieldsAsync(found.Value.Id, cancellationToken);
        return Result.Success<IReadOnlyList<AssistantActionField>>(FieldsOf(found.Value.ValueType, fields));
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        FormCatalogStoredRow catalog;
        if (draft.TargetId is { } targetId)
        {
            if (await FindTargetAsync(targetId, cancellationToken) is not { } target) return FormCatalogErrors.NotFound;
            catalog = target;
        }
        else
        {
            var found = await MatchTargetAsync(draft.Target, cancellationToken);
            if (found.IsFailure) return Invalid(TargetPath, found.Error.Code);
            catalog = found.Value;
        }
        var fields = await TargetFieldsAsync(catalog.Id, cancellationToken);

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var values = new List<AssistantActionResolvedValue>();
        foreach (var input in draft.Values)
        {
            if (input.Field != OptionsField || input.Value.ValueKind != JsonValueKind.Array)
            {
                errors[input.Field] = [ValidationError.ErrorCode];
                continue;
            }
            var ops = await ResolveOptionsAsync(catalog, fields, [.. input.Value.EnumerateArray()], errors, draft.RequireExactReferences, cancellationToken);
            var doubt = ops.Any(op => op.Doubt is not null) ? AssistantActionDoubts.Similar : null;
            values.Add(new(OptionsField, input.Value, JsonSerializer.SerializeToElement(ops, AssistantActionInputs.Json), doubt));
        }

        if (errors.Count > 0) return new ValidationError(errors);
        var resolution = new AssistantActionResolution(draft.Action, catalog.Id, catalog.Version, values);
        return resolution with { NeedsScreen = await NeedsScreenAsync(catalog.Id, OpsOf(resolution), cancellationToken) };
    }

    /// <summary>
    /// Vuelve a leer por id el catálogo y cada opción guardada que nombra: un catálogo que ya no es a mano y activo, o una opción
    /// por cambiar que ya no está, es <c>NotFound</c>; una por quitar que ya no está no cambia nada y no se muestra (ya se guardó,
    /// o la borró otra persona). Cada fila va como la dibuja el editor: <c>{op, key, row?}</c>, con el id de la opción como clave
    /// (el código, si es nueva) y su texto de ahora como nombre.
    /// </summary>
    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (await FindTargetAsync(resolution.TargetId, cancellationToken) is not { } catalog) return FormCatalogErrors.NotFound;
        var ops = OpsOf(resolution);
        var saved = await SavedAsync(catalog.Id, ops, cancellationToken);
        if (ops.Any(op => op.Id is { } id && op.Op != AssistantActionInputs.Remove && !saved.ContainsKey(id)))
            return FormCatalogErrors.ItemNotFound(OptionsField);
        var fields = (await TargetFieldsAsync(catalog.Id, cancellationToken)).ToDictionary(field => field.Field.Key, StringComparer.Ordinal);

        var names = await RecordNamesAsync(ops, fields, cancellationToken);
        var views = ops.Where(op => op.Id is not { } id || saved.ContainsKey(id)).Select(op => op.Id is { } id
            ? new AssistantActionValueView(OptionsField, JsonSerializer.SerializeToElement(new RowView(op.Op, id.ToString("D"),
                RowOf(op.Row, catalog.ValueType, fields)), AssistantActionInputs.Json), saved[id].Text, op.Doubt)
            { FieldName = saved[id].Text, Before = Before(saved[id], op.Row), RowLabels = RowLabelsOf(op.Row, fields, names) }
            : new AssistantActionValueView(OptionsField, JsonSerializer.SerializeToElement(new RowView(op.Op, op.Row!.Code!,
                RowOf(op.Row, catalog.ValueType, fields)), AssistantActionInputs.Json), null, null)
            { FieldName = op.Row.Text, Before = FormsTexts.Get("Proposal.Empty"), RowLabels = RowLabelsOf(op.Row, fields, names) });
        return new AssistantActionReview(new(catalog.Id, catalog.Name, catalog.Version), [.. views])
        { NeedsScreen = await NeedsScreenAsync(catalog.Id, ops, cancellationToken) };
    }

    // El texto de cada opción de otra fuente que propone una fila, en una sola lectura por fuente. Sin ellas la vista no la muestra.
    private async Task<Dictionary<Guid, string>> RecordNamesAsync(OptionOp[] ops, Dictionary<string, ActionField> fields, CancellationToken ct)
    {
        var chosen = ops.SelectMany(op => RecordsOf(op.Row, fields)).ToLookup(cell => cell.Field.Field.SourceCatalogId!.Value, cell => cell.Option);
        var names = new Dictionary<Guid, string>();
        foreach (var source in chosen)
            foreach (var item in await catalogs.ListItemsByIdsAsync(source.Key, [.. source.Distinct()], ct)) names[item.Id] = item.Text;
        return names;
    }

    private static Dictionary<string, string>? RowLabelsOf(OptionRow? row, Dictionary<string, ActionField> fields, Dictionary<Guid, string> names)
    {
        var labels = RecordsOf(row, fields).Where(cell => names.ContainsKey(cell.Option))
            .ToDictionary(cell => cell.Field.Column, cell => names[cell.Option], StringComparer.Ordinal);
        return labels.Count == 0 ? null : labels;
    }

    private static IEnumerable<(ActionField Field, Guid Option)> RecordsOf(OptionRow? row, Dictionary<string, ActionField> fields)
    {
        foreach (var (key, cell) in row?.Fields ?? [])
            if (fields.TryGetValue(key, out var field) && field.Field is { Type: FormCatalogFieldType.Catalog, SourceCatalogId: not null }
                && AssistantActionInputs.IdOf(cell) is { } option) yield return (field, option);
    }

    // Las celdas dinámicas pueden guardar identidades de otra fuente. Solo el editor reconstruye la fila completa.
    private async Task<bool> NeedsScreenAsync(Guid catalogId, OptionOp[] ops, CancellationToken ct) =>
        ops.Length is 0 or > AssistantActionLimits.MaxChatRows
        || ops.Any(op => op.Op == AssistantActionInputs.Remove || op.Row is { Active: false } or { Fields.Count: > 0 })
        || await forms.IsCatalogPublishedAsync(catalogId, ct);

    private static string? Before(FormCatalogStoredItemRow item, OptionRow? row)
    {
        if (row is null) return item.Text;
        if (row.Fields is { Count: > 0 }) return null;
        var values = new List<(string Field, string? Value)>();
        if (row.Code is not null) values.Add((CodeField, item.Code));
        if (row.Text is not null) values.Add((TextField, item.Text));
        if (row.Detail is not null) values.Add((DetailField, item.Detail));
        if (row.Value is not null) values.Add((ValueField, item.Value));
        if (row.Active.HasValue) values.Add((ActiveField,
            FormsTexts.Get(item.IsActive ? "Report.form_catalogs@1.Value.status.Active" : "Report.form_catalogs@1.Value.status.Inactive")));
        return values.Count == 1 ? values[0].Value : string.Join(" · ", values.Select(value =>
            $"{FormsTexts.Get("Action.catalogoptions.edit@1.Field.options." + value.Field)}: {value.Value}"));
    }

    /// <summary>
    /// Arma el pedido del editor con lo resuelto (lo nuevo y lo cambiado en <c>items</c>, con lo que cada opción tiene ahora, y lo
    /// quitado en <c>deleteItems</c>), corre su validador, las reglas de cada opción en memoria, el tope y el código único entre lo
    /// propuesto y lo guardado que queda, sin guardar.
    /// </summary>
    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
        await PrepareSaveAsync(resolution, null, writing: false, cancellationToken);

    Task<Result<AssistantActionSaveRequest>> IAssistantActionSaveSource.ValidateAsync(AssistantActionResolution resolution,
        uint? expectedVersion, CancellationToken cancellationToken) =>
        PrepareSaveAsync(resolution, expectedVersion, writing: true, cancellationToken);

    private async Task<Result<AssistantActionSaveRequest>> PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (await FindTargetAsync(resolution.TargetId, cancellationToken) is not { } catalog)
            return writing ? FormCatalogErrors.NotFound : Invalid(TargetPath, FormCatalogErrors.NotFoundCode);
        if (expectedVersion is { } version && catalog.Version != version) return RequestErrors.ConcurrencyConflict;
        var ops = OpsOf(resolution);
        var saved = await SavedAsync(catalog.Id, ops, cancellationToken);
        if (ops.Any(op => op.Id is { } id && !saved.ContainsKey(id))) return Invalid(OptionsField, FormCatalogErrors.ItemNotFoundCode);
        var fields = (await TargetFieldsAsync(catalog.Id, cancellationToken)).ToDictionary(field => field.Field.Key, StringComparer.Ordinal);

        var items = new List<(int Index, FormCatalogItemInput Input)>();
        for (var index = 0; index < ops.Length; index++)
        {
            if (ops[index] is not { Row: { } row } op) continue;
            var before = op.Id is { } id ? saved[id] : null;
            var delta = FieldDelta(row, fields, index);
            if (delta.IsFailure) return delta.Error;
            items.Add((index, new FormCatalogItemInput(before?.Id, before is null ? $"n{index}" : null, row.Code ?? before?.Code,
                row.Text ?? before?.Text, row.Detail ?? before?.Detail, row.Value ?? before?.Value, row.Active ?? before?.IsActive ?? true,
                delta.Value)));
        }
        Guid[] deleted = [.. ops.Where(op => op.Op == AssistantActionInputs.Remove).Select(op => op.Id!.Value)];
        var request = new UpdateFormCatalogRequest(catalog.Id, catalog.Name, catalog.Description, catalog.IsActive,
            expectedVersion ?? resolution.BaseVersion ?? catalog.Version, [.. items.Select(item => item.Input)], null, null, deleted, null, null, null);
        var failure = await RequestValidator.ValidateAsync(request, updateValidators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, FieldOfProperty);

        // Las reglas de cada opción que corre la ruta (el largo y el valor según el tipo), en memoria.
        var draft = FormCatalog.CreateManual(catalog.Name, catalog.Description, catalog.ValueType);
        foreach (var (index, input) in items)
        {
            var item = FormCatalogItem.Create(draft, index, input.Code!, input.Text!, input.Detail, input.Value, input.IsActive!.Value, 0);
            if (item.IsFailure) return Invalid($"{OptionsField}[{index}].{FieldOfCode(item.Error.Code)}", item.Error.Code);
        }
        var values = await CheckFieldValuesAsync(items, saved, fields, cancellationToken);
        if (values.IsFailure) return values.Error;
        var added = items.Count(item => item.Input.ItemId is null);
        if (FormCatalogItemsPolicy.CheckCapacity(catalog.TotalItems, deleted.Length, added).IsFailure)
            return Invalid(OptionsField, FormCatalogErrors.TooManyItemsCode);
        var codes = await CheckCodesAsync(catalog.Id, items, deleted, cancellationToken);
        if (codes.IsFailure) return codes.Error;
        return new AssistantActionSaveRequest(request);
    }

    // El delta de los campos de una fila por la identidad de cada campo, como lo manda el editor: una clave que ya no es de un campo
    // activo vuelve con su ruta.
    private static Result<IReadOnlyDictionary<Guid, JsonElement?>?> FieldDelta(OptionRow row, Dictionary<string, ActionField> fields,
        int index)
    {
        if (row.Fields is not { Count: > 0 } proposed) return Result.Success<IReadOnlyDictionary<Guid, JsonElement?>?>(null);
        var delta = new Dictionary<Guid, JsonElement?>();
        foreach (var (key, value) in proposed)
        {
            if (!fields.TryGetValue(key, out var actionField)) return Invalid($"{OptionsField}[{index}].{key}", FormCatalogErrors.FieldValueInvalidCode);
            delta[actionField.Field.Id] = value;
        }
        return Result.Success<IReadOnlyDictionary<Guid, JsonElement?>?>(delta);
    }

    // Lo que la ruta mira de cada valor, en memoria: su tipo, su largo y su rango (la regla de FormCatalogField.Check), que una opción
    // activa tenga el de cada campo obligatorio, con lo propuesto o lo guardado, y que una opción nueva de una fuente esté activa
    // (la guardada se conserva aunque esté dada de baja, lección 1). Que un valor único no se repita lo decide la ruta al guardar.
    private async Task<Result> CheckFieldValuesAsync(IReadOnlyList<(int Index, FormCatalogItemInput Input)> items,
        Dictionary<Guid, FormCatalogStoredItemRow> saved, Dictionary<string, ActionField> fields, CancellationToken cancellationToken)
    {
        if (fields.Count == 0) return Result.Success();
        var options = new List<(string Path, FormCatalogFieldOptionValue Value)>();
        foreach (var (index, input) in items)
        {
            var stored = input.ItemId is { } id ? FormCatalogItem.FieldValuesFromJson(saved[id].FieldValuesJson) : null;
            foreach (var actionField in fields.Values)
            {
                var field = actionField.Field;
                var path = $"{OptionsField}[{index}].{actionField.Column}";
                JsonElement? kept = stored is not null && stored.TryGetValue(field.Key, out var before) ? before : null;
                JsonElement? written = null;
                var proposed = input.Fields is not null && input.Fields.TryGetValue(field.Id, out written);
                var final = proposed ? written : kept;
                if (proposed && written is { ValueKind: not JsonValueKind.Null } value)
                {
                    var checkedValue = field.Check(value);
                    if (checkedValue.Issue is not null) return Invalid(path, FormCatalogErrors.FieldValueInvalidCode);
                    final = checkedValue.Canonical;
                    if (field.Type == FormCatalogFieldType.Catalog && final is { } canonical && FormCatalogFieldValues.OptionIdOf(canonical) is { } optionId)
                        options.Add((path, new FormCatalogFieldOptionValue(field, optionId,
                            kept is { } old ? FormCatalogFieldValues.OptionIdOf(old) : null)));
                }
                if (field.Required && input.IsActive == true && FormCatalogFieldValues.IsBlank(final))
                    return Invalid(path, FormCatalogErrors.FieldValueRequiredCode);
            }
        }
        if (options.Count == 0) return Result.Success();
        var accepted = await fieldOptions.CheckAsync([.. options.Select(option => option.Value)], cancellationToken);
        for (var index = 0; index < options.Count; index++)
            if (!accepted[index]) return Invalid(options[index].Path, FormCatalogErrors.FieldValueInvalidCode);
        return Result.Success();
    }

    // Las filas que escribió el modelo, en orden. Los parecidos de todas las claves se leen juntos, en una sola consulta: hasta 500
    // filas no hacen una lectura cada una.
    private async Task<List<OptionOp>> ResolveOptionsAsync(FormCatalogStoredRow catalog, IReadOnlyList<ActionField> fields,
        IReadOnlyList<JsonElement> elements, Dictionary<string, string[]> errors, bool requireExact, CancellationToken cancellationToken)
    {
        var byColumn = fields.ToDictionary(field => field.Column, StringComparer.Ordinal);
        var records = new List<RecordValue>();
        var read = new List<(string Path, string Op, string? Key, JsonElement? Written)>();
        for (var index = 0; index < elements.Count; index++)
        {
            var path = $"{OptionsField}[{index}]";
            if (AssistantActionInputs.TryReadRowOp(elements[index], out var op, out var key, out var written)) read.Add((path, op, key, written));
            else errors[path] = [ValidationError.ErrorCode];
        }

        string[] searches = [.. read.Where(item => item.Key is not null).Select(item => AssistantActionInputs.SearchOf(item.Key!))
            .Distinct(StringComparer.Ordinal)];
        IReadOnlyList<FormCatalogItemCandidateRow> found = searches.Length == 0 ? []
            : await catalogs.ListItemCandidatesAsync(catalog.Id, searches, AssistantActionLimits.Candidates, cancellationToken);
        var candidates = found.ToLookup(candidate => candidate.Search, StringComparer.Ordinal);

        var resolved = new List<OptionOp>();
        foreach (var (path, op, key, written) in read)
        {
            Guid? itemId = null;
            string? doubt = null;
            if (key is not null)
            {
                if (AssistantActionInputs.Match([.. candidates[AssistantActionInputs.SearchOf(key)]], OptionNames, key, requireExact) is not { } match)
                {
                    errors[path] = [FormCatalogErrors.ItemNotFoundCode];
                    continue;
                }
                // Dos operaciones sobre la misma opción no se dibujan: la pantalla aplica una por fila.
                if (resolved.Any(other => other.Id == match.Item.Id))
                {
                    errors[path] = [ValidationError.ErrorCode];
                    continue;
                }
                (itemId, doubt) = (match.Item.Id, match.Doubt);
            }

            OptionRow? row = null;
            if (written is { } cells && (row = ReadRow(catalog.ValueType, byColumn, cells, path, op == AssistantActionInputs.Add, errors, records)) is null)
                continue;
            resolved.Add(new OptionOp(op, itemId, row, doubt));
        }

        var doubtful = await ResolveRecordsAsync(records, errors, requireExact, cancellationToken);
        return [.. resolved.Select(op => op.Doubt is null && op.Row is not null && doubtful.Contains(op.Row)
            ? op with { Doubt = AssistantActionDoubts.Similar } : op)];
    }

    // La opción de la fuente que nombra el modelo en un campo «De un catálogo», por su código o su texto: los parecidos de cada fuente
    // se leen juntos, en una sola consulta por fuente. Sin parecidos vuelve al modelo. Una coincidencia exacta o única despeja la duda.
    private async Task<HashSet<OptionRow>> ResolveRecordsAsync(List<RecordValue> records, Dictionary<string, string[]> errors,
        bool requireExact, CancellationToken cancellationToken)
    {
        var doubtful = new HashSet<OptionRow>(ReferenceEqualityComparer.Instance);
        foreach (var source in records.GroupBy(record => record.Target.Field.SourceCatalogId!.Value))
        {
            string[] searches = [.. source.Select(record => AssistantActionInputs.SearchOf(record.Text)).Distinct(StringComparer.Ordinal)];
            var candidates = (await catalogs.ListItemCandidatesAsync(source.Key, searches, AssistantActionLimits.Candidates, cancellationToken))
                .ToLookup(candidate => candidate.Search, StringComparer.Ordinal);
            foreach (var record in source)
            {
                if (AssistantActionInputs.Match([.. candidates[AssistantActionInputs.SearchOf(record.Text)]], OptionNames,
                    record.Text, requireExact) is not { } match)
                {
                    errors[$"{record.Path}.{record.Target.Column}"] = [FormCatalogErrors.FieldValueInvalidCode];
                    continue;
                }
                record.Row.Fields![record.Target.Field.Key] = JsonSerializer.SerializeToElement(match.Item.Id.ToString("D"));
                if (match.Doubt is not null) doubtful.Add(record.Row);
            }
        }
        return doubtful;
    }

    // Lo que escribió el modelo en una fila, con los límites y el tipo de cada columna; el valor queda como texto canónico (C6), y el
    // de cada campo, como lo pide el PUT. La opción de un campo «De un catálogo» queda pendiente en records, que se resuelven juntos.
    private static OptionRow? ReadRow(FormCatalogValueType valueType, Dictionary<string, ActionField> catalogFields, JsonElement fields,
        string path, bool added, Dictionary<string, string[]> errors, List<RecordValue> records)
    {
        var failed = false;
        void Fail(string field, string code)
        {
            errors[$"{path}.{field}"] = [code];
            failed = true;
        }

        string? code = null, text = null, detail = null, value = null;
        bool? active = null;
        var values = new Dictionary<string, JsonElement?>(StringComparer.Ordinal);
        var pending = new List<(ActionField Target, string Text)>();
        foreach (var property in fields.EnumerateObject())
        {
            var cell = property.Value;
            switch (property.Name)
            {
                case CodeField:
                    code = cell.ValueKind == JsonValueKind.String ? cell.GetString()!.Trim() : null;
                    if (code is not { Length: > 0 and <= FormsTextLimits.OptionCode }) Fail(CodeField, ValidationError.ErrorCode);
                    break;
                case TextField:
                    text = cell.ValueKind == JsonValueKind.String ? cell.GetString()!.Trim() : null;
                    if (string.IsNullOrEmpty(text)) Fail(TextField, ValidationError.ErrorCode);
                    else if (text.Length > FormsTextLimits.OptionText) Fail(TextField, FormCatalogErrors.ItemTextTooLongCode);
                    break;
                case DetailField:
                    // Vacío borra el detalle, como dejarlo en blanco en la pantalla.
                    detail = cell.ValueKind == JsonValueKind.String ? cell.GetString()!.Trim() : null;
                    if (detail is null) Fail(DetailField, ValidationError.ErrorCode);
                    else if (detail.Length > FormsTextLimits.OptionDetail) Fail(DetailField, FormCatalogErrors.ItemDetailTooLongCode);
                    break;
                case ActiveField:
                    active = cell.ValueKind is JsonValueKind.True or JsonValueKind.False ? cell.GetBoolean() : null;
                    if (active is null) Fail(ActiveField, ValidationError.ErrorCode);
                    break;
                case ValueField:
                    // Uno de texto no tiene valor: el editor no muestra la columna.
                    value = valueType == FormCatalogValueType.Text ? null : CanonicalValue(valueType, cell);
                    if (value is null) Fail(ValueField, valueType == FormCatalogValueType.Text ? ValidationError.ErrorCode : FormCatalogErrors.ValueInvalidCode);
                    break;
                default:
                    if (catalogFields.TryGetValue(property.Name, out var target))
                    {
                        var field = target.Field;
                        if (cell.ValueKind == JsonValueKind.Null) values[field.Key] = null;
                        else if (field.Type == FormCatalogFieldType.Catalog)
                        {
                            if (cell.ValueKind == JsonValueKind.String && AssistantActionInputs.IsWritten(cell.GetString())) pending.Add((target, cell.GetString()!));
                            else Fail(target.Column, FormCatalogErrors.FieldValueInvalidCode);
                        }
                        else if (ContractValue(field, cell) is { } contract && field.Check(contract).Canonical is { } canonical) values[field.Key] = canonical;
                        else Fail(target.Column, FormCatalogErrors.FieldValueInvalidCode);
                        break;
                    }
                    // Una columna que el editor no tiene.
                    errors[path] = [ValidationError.ErrorCode];
                    failed = true;
                    break;
            }
        }

        if (added)
        {
            if (code is null) Fail(CodeField, ValidationError.ErrorCode);
            if (text is null) Fail(TextField, ValidationError.ErrorCode);
            if (value is null && valueType != FormCatalogValueType.Text) Fail(ValueField, FormCatalogErrors.ValueRequiredCode);
        }
        else if (code is null && text is null && detail is null && active is null && value is null && values.Count == 0 && pending.Count == 0)
        {
            errors[path] = [ValidationError.ErrorCode];
            failed = true;
        }
        if (failed) return null;
        var row = new OptionRow(code, text, detail, active, value, values.Count == 0 && pending.Count == 0 ? null : values);
        records.AddRange(pending.Select(item => new RecordValue(path, item.Target, item.Text, row)));
        return row;
    }

    // El valor que escribió el modelo, en la forma del contrato que lee FormCatalogField.Check: un número JSON pasa a texto canónico,
    // la fecha va ISO y sí/no, booleano. null si no es de su tipo.
    private static JsonElement? ContractValue(FormCatalogField field, JsonElement cell) => field.Type switch
    {
        FormCatalogFieldType.Text when cell.ValueKind == JsonValueKind.String => cell,
        FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber when cell.ValueKind == JsonValueKind.Number
            && cell.TryGetDecimal(out var number) => JsonSerializer.SerializeToElement(FormCatalogValueText.Number(number)),
        FormCatalogFieldType.Date when cell.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(cell.GetString(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) => cell,
        FormCatalogFieldType.YesNo when cell.ValueKind is JsonValueKind.True or JsonValueKind.False => cell,
        _ => null,
    };

    private static string? CanonicalValue(FormCatalogValueType valueType, JsonElement cell) => valueType switch
    {
        FormCatalogValueType.WholeNumber when cell.ValueKind == JsonValueKind.Number && cell.TryGetDecimal(out var whole)
            && whole == decimal.Truncate(whole) => FormCatalogValueText.Number(whole),
        FormCatalogValueType.DecimalNumber when cell.ValueKind == JsonValueKind.Number && cell.TryGetDecimal(out var number)
            => FormCatalogValueText.Number(number),
        FormCatalogValueType.Date when cell.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(cell.GetString(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            => FormCatalogValueText.Date(date),
        _ => null,
    };

    // La fila como la dibuja el editor: el valor, un número o una fecha ISO como sus campos (C6), y solo lo que se propone. El valor
    // de cada campo va por su columna en la acción (su clave, o field_* si choca con una fija, KAN-176), como lo lee el adaptador:
    // un número como número, la fecha ISO, sí/no, la identidad de la opción de la fuente y null, que limpia.
    private static Dictionary<string, object?>? RowOf(OptionRow? row, FormCatalogValueType valueType, Dictionary<string, ActionField> fields)
    {
        if (row is null) return null;
        var view = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (row.Code is { } code) view[CodeField] = code;
        if (row.Text is { } text) view[TextField] = text;
        if (row.Detail is { } detail) view[DetailField] = detail;
        if (row.Active is { } active) view[ActiveField] = active;
        if (row.Value is { } value)
            view[ValueField] = valueType == FormCatalogValueType.Date
                ? value
                : decimal.Parse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (row.Fields is { } cells)
            foreach (var (key, cell) in cells)
                if (fields.TryGetValue(key, out var target))
                    view[target.Column] = cell is { ValueKind: JsonValueKind.String } number
                        && target.Field.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber
                        && decimal.TryParse(number.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
                            ? parsed : cell;
        return view;
    }

    // El código único por catálogo, sin distinguir mayúsculas (como guarda la ruta): entre lo propuesto, y contra lo guardado que
    // no se borra ni cambia de código en la misma propuesta.
    private async Task<Result> CheckCodesAsync(Guid catalogId, List<(int Index, FormCatalogItemInput Input)> items,
        Guid[] deleted, CancellationToken cancellationToken)
    {
        if (items.Count == 0) return Result.Success();
        FormCatalogCodeProposal[] proposed = [.. items.Select(item => new FormCatalogCodeProposal(
            item.Index, item.Input.ItemId, FormCatalogItem.NormalizeCode(item.Input.Code!), item.Index))];
        var codes = proposed.Select(option => option.CodeNormalized).ToHashSet(StringComparer.Ordinal);
        FormCatalogExistingCode[] existing = [.. (await catalogs.ListItemsByCodesAsync(catalogId, codes, cancellationToken))
            .Select(holder => new FormCatalogExistingCode(holder.Id, holder.CodeNormalized, holder.Position))];
        return FormCatalogItemsPolicy.FindDuplicateCode(proposed, deleted, existing) is { } conflict
            ? Invalid($"{OptionsField}[{conflict.Index}].{CodeField}", FormCatalogErrors.DuplicateCodeCode)
            : Result.Success();
    }

    // Lo busca el lector con su búsqueda, entre los catálogos a mano; igual gana y, si no hay, uno solo parecido.
    private async Task<Result<FormCatalogStoredRow>> MatchTargetAsync(string? text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return FormCatalogErrors.NotFound;
        var found = (await catalogs.ListAsync(new ListFormCatalogsRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            PageSize = AssistantActionLimits.Candidates,
            Source = FormCatalogSourceFilter.Manual,
        }, contactsChannelAvailable: true, cancellationToken)).Items;
        var exact = found.Where(catalog => AssistantActionInputs.Same(catalog.Name, text)).ToArray();
        var candidates = exact.Length > 0 ? exact : found.Where(catalog => AssistantActionInputs.Contains(catalog.Name, text)).ToArray();
        return candidates.Length switch
        {
            0 => FormCatalogErrors.NotFound,
            // El editor no deja cambiar las opciones de uno dado de baja.
            1 when !candidates[0].IsActive => FormCatalogErrors.Inactive,
            1 => candidates[0],
            // Con varios catálogos parecidos no se elige uno: el modelo pregunta cuál.
            _ => FormCatalogErrors.Ambiguous,
        };
    }

    // El catálogo de una propuesta guardada, por su id: a mano y activo, como lo deja cambiar el editor.
    private async Task<FormCatalogStoredRow?> FindTargetAsync(Guid? catalogId, CancellationToken cancellationToken) =>
        catalogId is { } id && await catalogs.FindAsync(id, cancellationToken) is { Source: FormCatalogSource.Manual, IsActive: true } catalog
            ? catalog : null;

    // Los campos activos del catálogo, en su orden, cada uno con su columna sin chocar con las fijas (KAN-176): un campo normal usa
    // su clave; uno ya guardado cuya clave es una columna fija (como «active») usa «field_<clave>» (o «field_<clave>_2» si ya está).
    private async Task<ActionField[]> TargetFieldsAsync(Guid catalogId, CancellationToken cancellationToken) =>
        await catalogs.FindPresentationAsync(catalogId, cancellationToken) is { } stored
            ? MapActionFields(FormCatalogField.ListFromJson(stored.FieldsJson))
            : [];

    private static ActionField[] MapActionFields(IEnumerable<FormCatalogField> stored)
    {
        FormCatalogField[] active = [.. stored.Where(field => field.IsActive).OrderBy(field => field.Position)];
        var taken = new HashSet<string>(FixedColumns, StringComparer.Ordinal);
        foreach (var field in active)
            if (!FixedColumns.Contains(field.Key)) taken.Add(field.Key);

        var mapped = new ActionField[active.Length];
        for (var index = 0; index < active.Length; index++)
        {
            var field = active[index];
            if (!FixedColumns.Contains(field.Key))
            {
                mapped[index] = new ActionField(field, field.Key);
                continue;
            }

            var column = FreeColumn(CollisionPrefix + field.Key, taken);
            taken.Add(column);
            mapped[index] = new ActionField(field, column);
        }

        return mapped;
    }

    private static string FreeColumn(string baseName, HashSet<string> taken)
    {
        if (!taken.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = baseName + "_" + FormCatalogValueText.Number(number);
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    // Las opciones guardadas que nombra la propuesta que siguen en el catálogo, leídas por id.
    private async Task<Dictionary<Guid, FormCatalogStoredItemRow>> SavedAsync(Guid catalogId, IReadOnlyList<OptionOp> ops,
        CancellationToken cancellationToken)
    {
        Guid[] ids = [.. ops.Where(op => op.Id is not null).Select(op => op.Id!.Value).Distinct()];
        return (await catalogs.ListItemsByIdsAsync(catalogId, ids, cancellationToken)).ToDictionary(item => item.Id);
    }

    private static AssistantActionField[] FieldsOf(FormCatalogValueType valueType, IReadOnlyList<ActionField> fields) =>
    [
        new()
        {
            Name = OptionsField,
            Type = AssistantActionFieldType.Items,
            MaxItems = FormCatalogLimits.MaxDeleteItems,
            ItemKey = CodeField,
            ItemFields =
            [
                new() { Name = CodeField, Type = AssistantActionFieldType.Text, Required = true, MaxLength = FormsTextLimits.OptionCode },
                new() { Name = TextField, Type = AssistantActionFieldType.Text, Required = true, MaxLength = FormsTextLimits.OptionText },
                new() { Name = DetailField, Type = AssistantActionFieldType.LongText, MaxLength = FormsTextLimits.OptionDetail },
                new() { Name = ActiveField, Type = AssistantActionFieldType.Boolean },
                .. ValueInputs(valueType),
                .. fields.Select(FieldInput),
            ],
        },
    ];

    // Un campo como columna de la fila (spec 13, «Acciones del asistente»): su tipo en la lista cerrada y sus reglas como límites, el
    // largo de un texto (300 sin regla) y el rango de un número. Una fecha no lleva límites: el contrato solo tiene mínimo y máximo
    // numéricos. «De un catálogo» es un registro, que el modelo escribe como texto y resuelve el servidor.
    private static AssistantActionField FieldInput(ActionField target) => ColumnOf(target) with { Label = target.Field.Name };

    private static AssistantActionField ColumnOf(ActionField target) => target.Field.Type switch
    {
        FormCatalogFieldType.Text => new()
        {
            Name = target.Column,
            Type = AssistantActionFieldType.Text,
            MaxLength = target.Field.MaxLength ?? FormsTextLimits.FieldTextLength
        },
        FormCatalogFieldType.WholeNumber => new()
        {
            Name = target.Column,
            Type = AssistantActionFieldType.WholeNumber,
            Minimum = Bound(target.Field.Min),
            Maximum = Bound(target.Field.Max)
        },
        FormCatalogFieldType.DecimalNumber => new()
        {
            Name = target.Column,
            Type = AssistantActionFieldType.DecimalNumber,
            Minimum = Bound(target.Field.Min),
            Maximum = Bound(target.Field.Max)
        },
        FormCatalogFieldType.Date => new() { Name = target.Column, Type = AssistantActionFieldType.Date },
        FormCatalogFieldType.YesNo => new() { Name = target.Column, Type = AssistantActionFieldType.Boolean },
        _ => new() { Name = target.Column, Type = AssistantActionFieldType.Record },
    };

    private static decimal? Bound(string? canonical) => canonical is null ? null
        : decimal.Parse(canonical, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    // El valor, solo en uno tipado y con el tipo del catálogo.
    private static AssistantActionField[] ValueInputs(FormCatalogValueType valueType) => valueType switch
    {
        FormCatalogValueType.WholeNumber => [new() { Name = ValueField, Type = AssistantActionFieldType.WholeNumber, Required = true }],
        FormCatalogValueType.DecimalNumber => [new() { Name = ValueField, Type = AssistantActionFieldType.DecimalNumber, Required = true }],
        FormCatalogValueType.Date => [new() { Name = ValueField, Type = AssistantActionFieldType.Date, Required = true }],
        _ => [],
    };

    // Una opción se nombra por su código o por su texto, como se ve en el editor.
    private static IEnumerable<string> OptionNames(FormCatalogItemCandidateRow item) => [item.Code, item.Text];

    private static OptionOp[] OpsOf(AssistantActionResolution resolution) =>
        AssistantActionInputs.ResolvedOf(resolution, OptionsField) is { ValueKind: JsonValueKind.Array } array
            ? array.Deserialize<OptionOp[]>(AssistantActionInputs.Json) ?? []
            : [];

    // El pedido nombra los campos del HTTP; la propuesta, los de la pantalla.
    private static string FieldOfProperty(string property) => property switch
    {
        nameof(UpdateFormCatalogRequest.Items) or nameof(UpdateFormCatalogRequest.DeleteItems) => OptionsField,
        _ => TargetPath,
    };

    private static string FieldOfCode(string code) => code switch
    {
        FormCatalogErrors.ItemTextTooLongCode => TextField,
        FormCatalogErrors.ItemDetailTooLongCode => DetailField,
        _ => ValueField,
    };

    private static ValidationError Invalid(string path, string code) => AssistantActionInputs.Invalid(path, code);

    /// <summary>Una operación resuelta sobre las opciones: sumar, cambiar o quitar, la opción guardada, lo que cambia y su duda.</summary>
    private sealed record OptionOp(
        [property: JsonPropertyName("op")] string Op,
        [property: JsonPropertyName("id")] Guid? Id,
        [property: JsonPropertyName("row")] OptionRow? Row,
        [property: JsonPropertyName("doubt")] string? Doubt);

    /// <summary>
    /// Lo que se propone de una opción, ya leído: el valor como texto canónico, y el de cada campo por su clave, como lo pide el
    /// <c>PUT</c> (<c>null</c> lo limpia); null es lo que no se propone.
    /// </summary>
    private sealed record OptionRow(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("detail")] string? Detail,
        [property: JsonPropertyName("active")] bool? Active,
        [property: JsonPropertyName("value")] string? Value,
        [property: JsonPropertyName("fields")] Dictionary<string, JsonElement?>? Fields = null);

    /// <summary>Un campo activo del catálogo y su nombre de columna en la acción (su clave, o <c>field_*</c> si choca con una fija).</summary>
    private sealed record ActionField(FormCatalogField Field, string Column);

    /// <summary>La opción de la fuente que nombra el modelo en un campo «De un catálogo» de una fila, por resolver.</summary>
    private sealed record RecordValue(string Path, ActionField Target, string Text, OptionRow Row);

    /// <summary>Una fila de la propuesta como la dibuja el editor.</summary>
    private sealed record RowView(
        [property: JsonPropertyName("op")] string Op,
        [property: JsonPropertyName("key")] string Key,
        [property: JsonPropertyName("row")] Dictionary<string, object?>? Row);
}
