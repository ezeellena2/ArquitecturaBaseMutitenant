using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// La carga de una vez de un catálogo a mano (C7 a C11). La revisión lee lo pegado o el archivo y lo compara con lo guardado sin
/// abrir transacción. Aplicar vuelve a leer los mismos bytes fuera de la transacción, compara su SHA-256 y, en una sola UoW, toma
/// el bloqueo del catálogo, comprueba la versión, revalida el permiso y aplica todo junto: altas al final, cambios por código y,
/// al reemplazar, bajas de lo que no vino, con las confirmaciones que correspondan. Exportar toma la barrera de la persona, fuera
/// de toda UoW, y lee en lotes; la plantilla no la toma, porque no lee opciones. Desde la E13, los campos activos suman sus
/// columnas a las cuatro: la revisión y aplicar leen las opciones de las fuentes de los campos «De un catálogo» que vinieron (aplicar,
/// bajo el bloqueo del catálogo y de sus fuentes), y un campo único que vino lee todas las opciones, también al agregar.
/// </summary>
internal sealed class FormCatalogImportService(IFormCatalogReader reader, IFormCatalogRepository repository,
    FormCatalogImportAuthoringPolicy authoring, IFormCatalogSpreadsheet spreadsheet, FormCatalogFieldValuePolicy values,
    FormExportAccessGuard exportAccess, IPermissionService permissions, ICurrentUser user, IRequestValidator validator,
    IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormCatalogImportService> logger) : IFormCatalogImportService
{
    /// <summary>Las opciones que se leen por consulta al exportar o al revisar un reemplazo.</summary>
    internal const int BatchSize = 1_000;

    /// <summary>
    /// Cuántas identidades y claves de una fuente se buscan por separado. Con más, se lee la fuente entera de a tandas (a lo sumo
    /// diez, por el tope de opciones), que cuesta menos que buscarlas: así lo que se lee de una fuente queda acotado por el archivo
    /// cuando nombra pocas y por la fuente cuando nombra muchas (KAN-168).
    /// </summary>
    internal const int LookupLimit = 500;

    public Task<Result<FormCatalogImportPreviewResponse>> PreviewAsync(FormCatalogImportPreviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogImportPreviewResponse>(logger, clock, "PreviewFormCatalogImport", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var catalog = await reader.FindAsync(request.CatalogId, cancellationToken);
            if (catalog is null) return FormCatalogErrors.NotFound;
            var allowed = CanChange(catalog);
            if (allowed.IsFailure) return allowed.Error;
            if (catalog.Version != request.Version) throw new ConcurrencyConflictException("The catalog changed since it was read.");

            var fields = await ActiveFieldsAsync(catalog.Id, cancellationToken);
            var mode = request.Mode!.Value;
            var reading = await authoring.ReadInputAsync(catalog, request.FileName, request.Content, request.Source, mode, fields, cancellationToken);
            if (reading.IsFailure) return reading.Error;
            var file = reading.Value.File;
            var saved = ReadsAll(mode, fields, file)
                ? await ReadAllAsync(catalog.Id, cancellationToken)
                : await ReadByCodesAsync(catalog.Id, file, cancellationToken);
            var plan = FormCatalogImportPolicy.Decide(catalog.ValueType, mode, file, saved, catalog.ActiveItems,
                await ImportFieldsAsync(fields, file, saved, cancellationToken));
            return plan.ToPreview(catalog.Version, file.Sha256, file.SheetName, request.Page, request.PageSize);
        });
    }

    public Task<Result<VersionResponse>> ApplyAsync(ApplyFormCatalogImportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, clock, "ApplyFormCatalogImport", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var userId = user.UserId ?? throw new InvalidOperationException("Applying an import needs a signed-in person.");
            // El tipo no cambia desde el alta: los bytes se leen antes de abrir la transacción.
            var summary = await reader.FindAsync(request.CatalogId, cancellationToken);
            if (summary is null) return FormCatalogErrors.NotFound;
            var fields = await ActiveFieldsAsync(summary.Id, cancellationToken);
            var reading = await authoring.ReadInputAsync(summary, request.FileName, request.Content, request.Source, request.Mode!.Value,
                fields, cancellationToken);
            if (reading.IsFailure) return reading.Error;
            if (!string.Equals(reading.Value.File.Sha256, request.Sha256!.Trim(), StringComparison.OrdinalIgnoreCase))
                return FormCatalogImportErrors.FileChanged;

            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => ApplyCoreAsync(request, userId, fields, reading.Value, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return new VersionResponse(saved.Value.Version);
        });
    }

    public Task<Result<FormCatalogFileResponse>> ExportAsync(Guid catalogId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormCatalogFileResponse>(logger, clock, "ExportFormCatalog", async () =>
        {
            var lease = await exportAccess.TryTakeAsync(FormWorkLeaseKind.Export, cancellationToken);
            if (lease.IsFailure) return lease.Error;
            await using (lease.Value)
            {
                var read = await unitOfWork.ExecuteInTransactionAsync(ct => ReadExportAsync(catalogId, ct), CommitPolicy.OnSuccess,
                    cancellationToken);
                if (read.IsFailure) return read.Error;
                // La planilla se arma después del commit, ya sin el bloqueo: guardarla no demora a quien edita.
                var (catalog, fields, rows) = read.Value;
                var content = await spreadsheet.WriteAsync(FormCatalogExportBuilder.Layout(catalog.ValueType, withNotes: false, fields),
                    Rows(rows, cancellationToken), cancellationToken);
                var access = await exportAccess.CheckAsync(Permissions.Forms.CatalogsRead, cancellationToken);
                if (access.IsFailure) return access.Error;
                return new FormCatalogFileResponse(new MemoryStream(content), FormCatalogExportBuilder.MediaType,
                    FormCatalogExportBuilder.FileName(catalog.Name));
            }
        });

    /// <summary>
    /// Todas las tandas bajo el bloqueo del catálogo que toma cada edición (C4, <see cref="IFormCatalogRepository.LockAsync"/>):
    /// un borrado o un «Ordenar por…» renumera las posiciones, y a mitad de la lectura la planilla salteaba o repetía opciones
    /// (KAN-303). Quien edita espera solo la lectura.
    /// </summary>
    private async Task<Result<ExportRead>> ReadExportAsync(Guid catalogId, CancellationToken ct)
    {
        await repository.LockAsync([catalogId], ct);
        var catalog = await reader.FindAsync(catalogId, ct);
        if (catalog is null) return FormCatalogErrors.NotFound;
        if (catalog.Source != FormCatalogSource.Manual) return FormCatalogErrors.WrongSource;
        var culture = await values.CultureAsync(ct);
        var fields = await ActiveFieldsAsync(catalog.Id, ct);
        var rows = new List<IReadOnlyList<FormCatalogCell>>();
        await foreach (var row in ExportRowsAsync(catalog, culture.Profile, fields, values.YesOrNoText(true, culture),
            values.YesOrNoText(false, culture), ct))
            rows.Add(row);
        return new ExportRead(catalog, fields, rows);
    }

    public Task<Result<FormCatalogFileResponse>> GetTemplateAsync(FormCatalogTemplateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogFileResponse>(logger, clock, "GetFormCatalogTemplate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var valueType = request.ValueType ?? FormCatalogValueType.Text;
            IReadOnlyList<FormCatalogField> fields = [];
            // Con un catálogo (E13), el tipo es el suyo y sus campos activos suman sus columnas.
            if (request.CatalogId is { } catalogId)
            {
                var catalog = await reader.FindAsync(catalogId, cancellationToken);
                if (catalog is null) return FormCatalogErrors.NotFound;
                valueType = catalog.ValueType;
                fields = await ActiveFieldsAsync(catalog.Id, cancellationToken);
            }

            var profile = (await values.CultureAsync(cancellationToken)).Profile;
            var content = await spreadsheet.WriteAsync(FormCatalogExportBuilder.Layout(valueType, withNotes: true, fields),
                Rows([FormCatalogExportBuilder.Example(valueType, profile, fields.Count)], cancellationToken), cancellationToken);
            return new FormCatalogFileResponse(new MemoryStream(content), FormCatalogExportBuilder.MediaType,
                FormsTexts.Get("CatalogImport.TemplateFileName"));
        });
    }

    /// <summary>
    /// Bloqueo, lecturas, reglas y escrituras, en ese orden. Lo que se escribe se vuelve a decidir con lo guardado bajo el bloqueo,
    /// con las mismas reglas que la revisión: la versión igual garantiza que es lo mismo que se revisó. El bloqueo toma también el de
    /// las fuentes de los campos, como guardar el catálogo, así una opción de la fuente no cambia mientras se decide.
    /// </summary>
    private async Task<Result<FormCatalog>> ApplyCoreAsync(ApplyFormCatalogImportRequest request, Guid userId,
        IReadOnlyList<FormCatalogField> fields, (FormCatalogFile File, FormCatalogAuthoringOrigin? Origin) reading, CancellationToken ct)
    {
        var (file, origin) = reading;
        if (request.Source is { } source)
        {
            var verified = await authoring.ResolveAsync(source, request.CatalogId, request.Mode!.Value, forUpdate: true, ct);
            if (verified.IsFailure) return verified.Error;
            if (verified.Value.Spreadsheet != origin?.Spreadsheet) return FormProposalErrors.NotFound;
            origin = verified.Value;
        }
        await repository.LockWithSourcesAsync(request.CatalogId, [], ct);
        var expectedVersion = request.Version!.Value;
        if (origin?.AlreadyImported == true)
        {
            var current = await reader.FindAsync(request.CatalogId, ct);
            if (current is null) return FormCatalogErrors.NotFound;
            expectedVersion = current.Version;
        }
        var catalog = await repository.GetByIdAsync(request.CatalogId, expectedVersion, ct);
        if (catalog is null) return FormCatalogErrors.NotFound;
        if (origin?.AlreadyImported == true) return catalog;
        if (catalog.Version != request.Version) throw new ConcurrencyConflictException("The catalog changed since it was reviewed.");
        // El archivo se leyó con los campos de antes del bloqueo: si no son los guardados, el catálogo cambió.
        if (!ActiveFields(catalog.ReadFields()).SequenceEqual(fields))
            throw new ConcurrencyConflictException("The catalog fields changed since the file was read.");
        if (!await permissions.HasPermissionAsync(userId, Permissions.Forms.CatalogsManage, ct)) return AccessErrors.Wrong;
        var allowed = catalog.EnsureItemsCanChange();
        if (allowed.IsFailure) return allowed.Error;

        var replace = request.Mode == FormCatalogImportMode.Replace;
        var items = ReadsAll(request.Mode!.Value, fields, file)
            ? await repository.ListAllItemsAsync(catalog.Id, ct)
            : await repository.ListItemsByCodesAsync(catalog.Id, Codes(file), ct);
        var saved = items.Select(Snapshot).ToList();
        var plan = FormCatalogImportPolicy.Decide(catalog.ValueType, request.Mode!.Value, file, saved, saved.Count(item => item.IsActive),
            await ImportFieldsAsync(fields, file, saved, ct));
        if (plan.ErrorRows > 0 && request.SkipErrorRows != true) return FormCatalogImportErrors.ConfirmationRequired;
        if (plan.ConfirmDeactivations && request.ConfirmedDeactivations != plan.Deactivations.Count)
            return FormCatalogImportErrors.ConfirmationRequired;

        var additions = plan.Writes.Count(write => write.ItemId is null);
        var total = replace ? items.Count : await repository.CountItemsAsync(catalog.Id, ct);
        var capacity = FormCatalogItemsPolicy.CheckCapacity(total, removed: 0, created: additions);
        if (capacity.IsFailure) return capacity.Error;

        var byId = items.ToDictionary(item => item.Id);
        var next = (replace ? (items.Count == 0 ? null : items.Max(item => item.Position)) : await repository.FindLastPositionAsync(catalog.Id, ct))
            ?? -1;
        foreach (var write in plan.Writes)
        {
            if (write.ItemId is { } itemId)
            {
                var edited = byId[itemId].Edit(catalog, write.Row, write.Code, write.Text, write.Detail, write.Value);
                if (edited.IsFailure) return edited.Error;
                var changed = byId[itemId].SetFieldValues(catalog, write.Row, write.Fields);
                if (changed.IsFailure) return changed.Error;
                continue;
            }

            var created = FormCatalogItem.Create(catalog, write.Row, write.Code, write.Text, write.Detail, write.Value, isActive: true,
                position: ++next);
            if (created.IsFailure) return created.Error;
            var valued = created.Value.SetFieldValues(catalog, write.Row, write.Fields);
            if (valued.IsFailure) return valued.Error;
            repository.Add(created.Value);
        }

        foreach (var itemId in plan.Deactivations) byId[itemId].Deactivate();
        repository.MarkUpdated(catalog);
        if (origin is not null) authoring.RecordApplied(origin, catalog.Id);
        return catalog;
    }

    /// <summary>
    /// Los campos activos del catálogo, en su orden: los que suman columnas al importar, a la plantilla y a la exportación. Se leen sin
    /// contar los valores de cada clave, que recorrería todas las opciones para tirar la cuenta.
    /// </summary>
    private async Task<IReadOnlyList<FormCatalogField>> ActiveFieldsAsync(Guid catalogId, CancellationToken ct) =>
        await reader.FindPresentationAsync(catalogId, ct) is { } stored ? ActiveFields(FormCatalogField.ListFromJson(stored.FieldsJson)) : [];

    private static List<FormCatalogField> ActiveFields(IEnumerable<FormCatalogField> fields) =>
        [.. fields.Where(field => field.IsActive).OrderBy(field => field.Position)];

    /// <summary>Reemplazar da de baja lo que no vino, y un campo único que vino se compara con todas las opciones activas.</summary>
    private static bool ReadsAll(FormCatalogImportMode mode, IReadOnlyList<FormCatalogField> fields, FormCatalogFile file) =>
        mode == FormCatalogImportMode.Replace || fields.Any(field => field.Unique && file.HasField(field.Id));

    /// <summary>
    /// Los campos para decidir: las opciones nombradas o ya guardadas de las fuentes de los campos «De un catálogo» que vinieron, y
    /// cómo se lee un valor en la cultura del pedido, para el antes y el después de un cambio.
    /// </summary>
    private async Task<FormCatalogImportFields> ImportFieldsAsync(IReadOnlyList<FormCatalogField> fields, FormCatalogFile file,
        IReadOnlyList<FormCatalogStoredItemRow> saved, CancellationToken ct)
    {
        if (fields.Count == 0) return FormCatalogImportFields.None;
        var options = await ImportOptionsAsync(fields, file, saved, ct);
        var culture = await values.CultureAsync(ct);
        return new FormCatalogImportFields(fields, options,
            (field, value) => values.TextOf(field, value, culture, optionId => options.TextOf(field.SourceCatalogId, optionId)));
    }

    /// <summary>
    /// Las opciones de cada fuente que nombra el archivo o que tenían guardadas las opciones alcanzadas por sus códigos, sin los
    /// valores de sus propios campos: buscadas por identidad, por código y, solo si ningún código la nombra, por texto, o la fuente
    /// entera, de a tandas, si son más de <see cref="LookupLimit"/>. Cada fuente cuesta a lo sumo tres lecturas, o las tandas de la
    /// fuente entera.
    /// </summary>
    private async Task<FormCatalogFieldOptions> ImportOptionsAsync(IReadOnlyList<FormCatalogField> fields, FormCatalogFile file,
        IReadOnlyList<FormCatalogStoredItemRow> saved, CancellationToken ct)
    {
        var catalogFields = fields.Where(field => field.Type == FormCatalogFieldType.Catalog && field.SourceCatalogId is not null
            && file.HasField(field.Id)).ToList();
        if (catalogFields.Count == 0) return FormCatalogFieldOptions.None;

        var presentCodes = Codes(file).ToHashSet(StringComparer.Ordinal);
        var matchedSaved = saved.Where(item => presentCodes.Contains(item.CodeNormalized))
            .Select(item => FormCatalogItem.FieldValuesFromJson(item.FieldValuesJson)).ToList();
        var options = new Dictionary<Guid, IReadOnlyList<FormCatalogOptionRow>>();
        foreach (var group in catalogFields.GroupBy(field => field.SourceCatalogId!.Value))
        {
            var named = NamedOptions.In([.. group], matchedSaved, file);
            if (named.Count > LookupLimit)
            {
                options[group.Key] = await ReadSourceAsync(group.Key, ct);
                continue;
            }

            var found = await LoadOptionsByIdsAsync(group.Key, named.Ids, ct);
            // Una celda con forma de identidad que no es de la fuente puede ser un código o un texto.
            foreach (var (cellId, key) in named.IdCells)
                if (!found.ContainsKey(cellId)) named.Keys.Add(key);
            await AddByKeysAsync(group.Key, named.Keys, found, textOfCoded: false, ct);
            options[group.Key] = [.. found.Values.OrderBy(row => row.Position).ThenBy(row => row.Id)];
        }

        return new FormCatalogFieldOptions(options);
    }

    /// <summary>
    /// Suma a <paramref name="found"/> las opciones de la fuente con esos códigos y, para cada clave que ningún código nombra, las
    /// activas con ese texto (<see cref="IFormCatalogReader.ListOptionsByTextsAsync"/>, una sola pasada por la fuente). Al importar, un
    /// código alcanza; al exportar (<paramref name="textOfCoded"/>), una opción cuyo código es su propio texto necesita saber además
    /// si otra activa comparte ese texto.
    /// </summary>
    private async Task AddByKeysAsync(Guid sourceId, HashSet<string> keys, Dictionary<Guid, FormCatalogOptionRow> found,
        bool textOfCoded, CancellationToken ct)
    {
        if (keys.Count == 0) return;
        var coded = new Dictionary<string, FormCatalogOptionRow>(StringComparer.Ordinal);
        foreach (var row in await reader.ListOptionsByCodesAsync(sourceId, keys, ct))
        {
            found[row.Id] = row;
            coded[row.CodeNormalized] = row;
        }

        List<string> byText = [.. keys.Where(key => !coded.TryGetValue(key, out var option)
            || (textOfCoded && string.Equals(FormCatalogItem.NormalizeCode(option.Text), key, StringComparison.Ordinal)))];
        if (byText.Count == 0) return;
        foreach (var row in await reader.ListOptionsByTextsAsync(sourceId, byText, ct)) found[row.Id] = row;
    }

    /// <summary>La fuente entera, activas y dadas de baja, de a tandas por posición y sin los valores de sus campos.</summary>
    private async Task<IReadOnlyList<FormCatalogOptionRow>> ReadSourceAsync(Guid sourceId, CancellationToken ct) =>
        await FormCatalogBatches.ReadAllAsync(BatchSize,
            (after, size, token) => reader.ListOptionBatchAsync(sourceId, after, size, token), row => row.Position, ct);

    private static Result CanChange(FormCatalogStoredRow catalog)
    {
        if (catalog.Source != FormCatalogSource.Manual) return FormCatalogErrors.WrongSource;
        return catalog.IsActive || catalog.IsPendingProposal ? Result.Success() : FormCatalogErrors.Inactive;
    }

    /// <summary>Todas las opciones, en lotes por posición: un reemplazo da de baja lo que no vino.</summary>
    private Task<List<FormCatalogStoredItemRow>> ReadAllAsync(Guid catalogId, CancellationToken ct) =>
        FormCatalogBatches.ReadAllAsync(BatchSize,
            (after, size, token) => reader.ListItemBatchAsync(catalogId, after, size, token), row => row.Position, ct);

    /// <summary>Lo pegado agrega: solo hacen falta las opciones con los códigos que vinieron.</summary>
    private async Task<List<FormCatalogStoredItemRow>> ReadByCodesAsync(Guid catalogId, FormCatalogFile file, CancellationToken ct)
    {
        var found = new List<FormCatalogStoredItemRow>();
        foreach (var chunk in Codes(file).Chunk(BatchSize)) found.AddRange(await reader.ListItemsByCodesAsync(catalogId, chunk, ct));
        return found;
    }

    private IAsyncEnumerable<IReadOnlyList<FormCatalogStoredItemRow>> BatchesAsync(Guid catalogId, CancellationToken ct) =>
        FormCatalogBatches.StreamAsync(BatchSize,
            (after, size, token) => reader.ListItemBatchAsync(catalogId, after, size, token), row => row.Position, ct);

    private async IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> ExportRowsAsync(FormCatalogStoredRow catalog, CultureProfile profile,
        IReadOnlyList<FormCatalogField> fields, string yes, string no, [EnumeratorCancellation] CancellationToken ct)
    {
        Dictionary<Guid, ExportSource> sources = fields
            .Where(field => field.Type == FormCatalogFieldType.Catalog && field.SourceCatalogId is not null)
            .GroupBy(field => field.SourceCatalogId!.Value)
            .ToDictionary(group => group.Key, group => new ExportSource(group.Key, [.. group]));
        var export = new FormCatalogExportFields(fields, (sourceId, optionId) =>
            sourceId is { } id && sources.TryGetValue(id, out var source) && source.Texts.TryGetValue(optionId, out var text)
                ? text : optionId.ToString("D"), yes, no);
        await foreach (var batch in BatchesAsync(catalog.Id, ct))
        {
            if (sources.Count > 0)
            {
                List<IReadOnlyDictionary<string, JsonElement>> values =
                    [.. batch.Select(item => FormCatalogItem.FieldValuesFromJson(item.FieldValuesJson))];
                foreach (var source in sources.Values) await AddExportTextsAsync(source, values, ct);
            }

            foreach (var item in batch) yield return FormCatalogExportBuilder.Row(item, catalog.ValueType, profile, export);
        }
    }

    /// <summary>
    /// Lo que va en la celda de cada opción de la fuente que el lote nombra por primera vez
    /// (<see cref="FormCatalogFieldOptions.ExportText"/>). La primera vez, si son hasta <see cref="LookupLimit"/>, se buscan ellas y
    /// lo que dice si su texto las nombra solo a ellas; la fuente que el catálogo nombra más (más opciones, o nuevas en otro lote)
    /// se lee entera una sola vez, así exportar cuesta por fuente a lo sumo una búsqueda y las tandas de la fuente entera, no una
    /// búsqueda por lote.
    /// </summary>
    private async Task AddExportTextsAsync(ExportSource source, IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> batch,
        CancellationToken ct)
    {
        var missing = new HashSet<Guid>();
        foreach (var values in batch)
            foreach (var field in source.Fields)
                if (FormCatalogFieldValues.StoredOptionId(values, field.Key) is { } optionId && !source.Texts.ContainsKey(optionId))
                    missing.Add(optionId);
        if (missing.Count == 0) return;

        if (!source.IsComplete && (source.Searched || missing.Count > LookupLimit))
        {
            source.Complete(await ReadSourceAsync(source.Id, ct));
        }
        else if (!source.IsComplete)
        {
            var found = await LoadOptionsByIdsAsync(source.Id, missing, ct);
            List<FormCatalogOptionRow> direct = [.. found.Values];
            // Un texto con forma de identidad nombra antes a esa opción, y uno que es el código o el texto de otra, a esa otra.
            var guidTexts = direct.Select(option => Guid.TryParse(option.Text, out var textId) ? textId : (Guid?)null).OfType<Guid>()
                .Where(textId => !found.ContainsKey(textId));
            foreach (var (textId, row) in await LoadOptionsByIdsAsync(source.Id, guidTexts, ct)) found[textId] = row;
            await AddByKeysAsync(source.Id, direct.Select(option => FormCatalogItem.NormalizeCode(option.Text))
                .ToHashSet(StringComparer.Ordinal), found, textOfCoded: true, ct);
            source.Searched = true;
            source.Add(found.Values);
        }

        var options = source.Options();
        foreach (var optionId in missing) source.Texts[optionId] = options.ExportText(source.Id, optionId);
    }

    private async Task<Dictionary<Guid, FormCatalogOptionRow>> LoadOptionsByIdsAsync(Guid sourceId, IEnumerable<Guid> optionIds,
        CancellationToken ct)
    {
        var loaded = new Dictionary<Guid, FormCatalogOptionRow>();
        foreach (var chunk in optionIds.Distinct().Chunk(BatchSize))
            foreach (var row in await reader.ListOptionsByIdsAsync(sourceId, chunk, ct))
                loaded[row.Id] = row;
        return loaded;
    }

    /// <summary>Las filas ya leídas, cortando si se cancela el pedido: armar la planilla no consulta nada que lo note.</summary>
    private static async IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> Rows(IReadOnlyList<IReadOnlyList<FormCatalogCell>> rows,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    private sealed record ExportRead(FormCatalogStoredRow Catalog, IReadOnlyList<FormCatalogField> Fields,
        IReadOnlyList<IReadOnlyList<FormCatalogCell>> Rows);

    private static string[] Codes(FormCatalogFile file) =>
        [.. file.Rows.Where(row => row.Code is { Length: <= FormsTextLimits.OptionCode }).Select(row => FormCatalogItem.NormalizeCode(row.Code!))
            .Distinct(StringComparer.Ordinal)];

    private static FormCatalogStoredItemRow Snapshot(FormCatalogItem item) => new(item.Id, item.Code, item.CodeNormalized, item.Text,
        item.Detail, item.ValueText(), item.Position, item.IsActive, item.FieldValuesJson);

    /// <summary>
    /// Lo que las celdas de los campos de una fuente nombran (identidades, y códigos o textos ya normalizados) y las identidades que
    /// tenían guardadas las opciones alcanzadas. Una celda con forma de identidad guarda además su clave, por si no es de la fuente.
    /// </summary>
    private sealed class NamedOptions
    {
        public HashSet<Guid> Ids { get; } = [];
        public Dictionary<Guid, string> IdCells { get; } = [];
        public HashSet<string> Keys { get; } = new(StringComparer.Ordinal);
        public int Count => Ids.Count + IdCells.Count + Keys.Count;

        public static NamedOptions In(IReadOnlyList<FormCatalogField> fields,
            IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> stored, FormCatalogFile file)
        {
            var named = new NamedOptions();
            foreach (var values in stored)
                foreach (var field in fields)
                    if (FormCatalogFieldValues.StoredOptionId(values, field.Key) is { } storedId) named.Ids.Add(storedId);
            foreach (var row in file.Rows.Where(candidate => candidate.Fields is not null))
                foreach (var field in fields)
                    if (row.Fields!.TryGetValue(field.Id, out var cell) && cell.Raw is { } raw) named.Add(raw.Trim());
            return named;
        }

        private void Add(string cell)
        {
            if (cell.Length == 0) return;
            var key = cell.Length <= FormsTextLimits.OptionCode ? FormCatalogItem.NormalizeCode(cell) : null;
            if (Guid.TryParse(cell, out var id))
            {
                Ids.Add(id);
                if (key is not null) IdCells[id] = key;
            }
            else if (key is not null)
            {
                Keys.Add(key);
            }
        }

        public override string ToString() => nameof(NamedOptions);
    }

    /// <summary>
    /// Lo leído de una fuente al exportar: sus opciones, si ya se buscó o se leyó entera, y lo que va en la celda de cada opción
    /// que el catálogo ya nombró.
    /// </summary>
    private sealed class ExportSource(Guid id, IReadOnlyList<FormCatalogField> fields)
    {
        private readonly Dictionary<Guid, FormCatalogOptionRow> _rows = [];
        private FormCatalogFieldOptions? _options;

        public Guid Id => id;
        public IReadOnlyList<FormCatalogField> Fields => fields;
        public bool Searched { get; set; }
        public bool IsComplete { get; private set; }
        public Dictionary<Guid, string> Texts { get; } = [];

        public void Add(IEnumerable<FormCatalogOptionRow> rows)
        {
            foreach (var row in rows) _rows[row.Id] = row;
            _options = null;
        }

        public void Complete(IEnumerable<FormCatalogOptionRow> rows)
        {
            Add(rows);
            IsComplete = true;
        }

        public FormCatalogFieldOptions Options() => _options ??= new FormCatalogFieldOptions(
            new Dictionary<Guid, IReadOnlyList<FormCatalogOptionRow>> { [id] = [.. _rows.Values] });

        public override string ToString() => nameof(ExportSource);
    }
}
