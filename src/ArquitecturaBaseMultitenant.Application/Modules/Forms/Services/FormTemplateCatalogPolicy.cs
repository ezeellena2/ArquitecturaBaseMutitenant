using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormTemplateCatalogPolicy
{
    public static Result CheckShape(FormTemplateDraft draft)
    {
        var ids = new HashSet<Guid>();
        for (var index = 0; index < draft.Catalogs.Count; index++)
        {
            var catalog = draft.Catalogs[index];
            if (catalog is null || catalog.CatalogRef == Guid.Empty || !ids.Add(catalog.CatalogRef)
                || !Enum.IsDefined(catalog.Source) || !Enum.IsDefined(catalog.ValueType)
                || !HasCatalogShape(catalog))
                return Invalid($"catalogs.{index}");
            if (catalog.Source != FormCatalogSource.Manual &&
                (catalog.Fields.Count > 0 || catalog.Items.Count > 0 || catalog.Presentation is not null || catalog.ValueType != FormCatalogValueType.Text))
                return Invalid($"catalogs.{index}.source");
        }

        return Result.Success();
    }

    /// <summary>
    /// La forma y los largos máximos, que se comprueban ya al guardar el borrador para que no se acumule texto que la publicación
    /// rechazaría; las reglas de contenido (vacíos, repetidos, referencias) quedan para la publicación.
    /// </summary>
    private static bool HasCatalogShape(FormTemplateCatalog catalog) =>
        catalog.Name is { Length: <= TextLimits.ShortName }
        && catalog.Fields is { Count: <= FormCatalogField.MaxActive }
        && catalog.Items is { Count: <= FormTemplateLimits.ManualItems }
        && catalog.Fields.All(field => field is { Key.Length: <= FormsTextLimits.FieldKey, Name.Length: <= FormsTextLimits.FieldName }
            && !(field.Min?.Length > FormsTextLimits.ChoiceValue) && !(field.Max?.Length > FormsTextLimits.ChoiceValue))
        && catalog.Items.All(item => item is { Code.Length: <= FormsTextLimits.OptionCode, Text.Length: <= FormsTextLimits.OptionText }
            && !(item.Detail?.Length > FormsTextLimits.OptionDetail) && !(item.Value?.Length > FormsTextLimits.ChoiceValue) &&
            (item.Fields is null || item.Fields.Count <= FormCatalogField.MaxStored &&
                item.Fields.Values.All(value => value is null or { ValueKind: JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null }
                    || value is { ValueKind: JsonValueKind.String } text && text.GetString()!.Length <= FormsTextLimits.FieldTextLength)))
        && (catalog.Presentation is null || catalog.Presentation is
            { Title.Count: <= FormDraft.MaxPresentationPlaces, Description.Count: <= FormDraft.MaxPresentationPlaces });

    public static Result Check(FormTemplateDraft draft, FormDraft form)
    {
        var copies = BuildCopies(draft);
        return copies.IsSuccess
            ? CheckQuestions(draft, form, copies.Value)
            : copies.Error;
    }

    /// <summary>Arma catálogos y opciones desconectados de la BD, con sus referencias de plantilla resueltas.</summary>
    public static Result<IReadOnlyDictionary<Guid, FormTemplateCatalogCopy>> BuildCopies(FormTemplateDraft draft)
    {
        var shape = CheckShape(draft);
        if (shape.IsFailure) return shape.Error;
        var catalogs = new Dictionary<Guid, FormCatalog>();
        var manual = new Dictionary<Guid, ManualCatalog>();
        for (var index = 0; index < draft.Catalogs.Count; index++)
        {
            var source = draft.Catalogs[index];
            if (string.IsNullOrWhiteSpace(source.Name) || source.Name.Trim().Length > TextLimits.ShortName)
                return Invalid($"catalogs.{index}.name");
            catalogs.Add(source.CatalogRef, CreateCatalog(source));
        }
        for (var index = 0; index < draft.Catalogs.Count; index++)
        {
            var source = draft.Catalogs[index];
            if (source.Source != FormCatalogSource.Manual) continue;
            var built = BuildManual(source, catalogs, $"catalogs.{index}");
            if (built.IsFailure) return built.Error;
            manual.Add(source.CatalogRef, built.Value);
        }

        var byInstanceId = manual.Values.ToDictionary(catalog => catalog.Catalog.Id);
        foreach (var catalog in manual.Values)
        {
            var checkedOptions = CheckOptions(catalog, byInstanceId);
            if (checkedOptions.IsFailure) return checkedOptions.Error;
        }

        return catalogs.ToDictionary(pair => pair.Key, pair => new FormTemplateCatalogCopy(pair.Value,
            manual.TryGetValue(pair.Key, out var details) ? [.. details.Items.Values.Select(item => item.Item)] : []));
    }

    private static FormCatalog CreateCatalog(FormTemplateCatalog source) => source.Source switch
    {
        FormCatalogSource.Manual => FormCatalog.CreateManual(source.Name, null, source.ValueType),
        FormCatalogSource.Members => FormCatalog.CreateMembers(source.Name, null, new(MembersCatalogSource.Version, [], false, null, null, null)),
        FormCatalogSource.Contacts => FormCatalog.CreateContacts(source.Name, null, new(ContactsCatalogSource.Version, [], false, null, null, null)),
        _ => throw new InvalidOperationException("The catalog source was already validated."),
    };

    private static Result<ManualCatalog> BuildManual(FormTemplateCatalog source, Dictionary<Guid, FormCatalog> all, string path)
    {
        // Como en la E12, un campo «elegir de otro catálogo» solo sale de un catálogo a mano: los de miembros y contactos no tienen opciones propias.
        if (source.Fields.Any(field => field is null || field.SourceCatalogRef is { } id &&
            (id == source.CatalogRef || !all.TryGetValue(id, out var origin) || origin.Source != FormCatalogSource.Manual)))
            return Invalid(path + ".fields");
        var catalog = all[source.CatalogRef];
        var fields = catalog.SetTemplateFields([.. source.Fields.Select(field => new FormCatalogFieldDraft(field.Id,
            field.Key, field.Name, field.Type, field.SourceCatalogRef is { } reference ? all[reference].Id : null, field.Required, field.Unique,
            field.MaxLength, field.Min, field.Max, field.Role))]);
        if (fields.IsFailure) return Rebase(fields.Error, path + ".fields", path);
        if (!CheckPresentation(catalog, FormTemplateDraftBuilder.ToPresentation(source.Presentation)))
            return Invalid(path + ".presentation");

        var items = new Dictionary<string, CheckedItem>(StringComparer.Ordinal);
        for (var index = 0; index < source.Items.Count; index++)
        {
            var item = source.Items[index];
            if (item is null || string.IsNullOrWhiteSpace(item.Code) || item.Code.Trim().Length > FormsTextLimits.OptionCode)
                return Invalid($"{path}.items.{index}.code");
            if (string.IsNullOrWhiteSpace(item.Text)) return Invalid($"{path}.items.{index}.text");
            var built = FormCatalogItem.Create(catalog, index, item.Code, item.Text, item.Detail, item.Value, true, index + 1);
            if (built.IsFailure) return Rebase(built.Error, $"{path}.items.{index}", path);
            if (!items.TryAdd(built.Value.CodeNormalized, new(built.Value, item.Fields, index)))
                return Invalid($"{path}.items.{index}.code");
        }

        return new ManualCatalog(catalog, fields.Value.ToDictionary(field => field.Id), items, path);
    }

    private static Result CheckOptions(ManualCatalog manual, Dictionary<Guid, ManualCatalog> sources)
    {
        var uniques = manual.Fields.Values.Where(field => field.Unique)
            .ToDictionary(field => field.Key, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var item in manual.Items.Values)
        {
            var delta = new Dictionary<Guid, JsonElement?>();
            foreach (var (fieldId, value) in item.Fields ?? EmptyFieldValues)
            {
                var converted = ResolveValue(manual, sources, item.Index, fieldId, value);
                if (converted.IsFailure) return converted.Error;
                delta.Add(fieldId, converted.Value);
            }

            var changed = item.Item.SetFieldValues(manual.Catalog, item.Index, delta);
            if (changed.IsFailure) return Rebase(changed.Error, $"{manual.Path}.items.{item.Index}.fields", manual.Path);
            foreach (var (key, value) in item.Item.ReadFieldValues())
                if (uniques.TryGetValue(key, out var seen) && FormCatalogFieldValues.UniqueKeyOf(value) is { } comparable && !seen.Add(comparable))
                    return Invalid($"{manual.Path}.items.{item.Index}.fields");
        }

        return Result.Success();
    }

    private static Result<JsonElement?> ResolveValue(ManualCatalog manual, Dictionary<Guid, ManualCatalog> catalogs,
        int index, Guid fieldId, JsonElement? value)
    {
        if (!manual.Fields.TryGetValue(fieldId, out var field))
            return Invalid($"{manual.Path}.items.{index}.fields.{fieldId:D}");
        if (field.Type != FormCatalogFieldType.Catalog || value is null or { ValueKind: JsonValueKind.Null }) return value;
        if (field.SourceCatalogId is not { } source || !catalogs.TryGetValue(source, out var catalog)
            || value is not { ValueKind: JsonValueKind.String } text || string.IsNullOrWhiteSpace(text.GetString())
            || !catalog.Items.TryGetValue(FormCatalogItem.NormalizeCode(text.GetString()!), out var option))
            return Invalid($"{manual.Path}.items.{index}.fields.{fieldId:D}");
        return JsonSerializer.SerializeToElement(option.Item.Id.ToString("D"));
    }

    private static Result CheckQuestions(FormTemplateDraft draft, FormDraft form, IReadOnlyDictionary<Guid, FormTemplateCatalogCopy> copies)
    {
        var source = draft.Catalogs.ToDictionary(catalog => catalog.CatalogRef);
        var byQuestion = form.Questions.ToDictionary(question => question.FieldId);
        var codes = copies.ToDictionary(pair => pair.Key, pair => pair.Value.Items.Select(item => item.CodeNormalized).ToHashSet(StringComparer.Ordinal));
        var earlier = new Dictionary<Guid, Guid>();
        for (var index = 0; index < form.Questions.Count; index++)
        {
            var question = form.Questions[index];
            var path = $"questions.{index}";
            if (FindLogicFailure(draft.Questions[index], question, byQuestion, source, codes) is { } field)
                return Invalid(path + field);
            if (question.CatalogId is not { } catalogId) continue;
            if (!source.TryGetValue(catalogId, out var catalog)) return Invalid(path + ".catalogRef");
            var copy = copies[catalogId];
            if (catalog.Source == FormCatalogSource.Manual && copy.Items.Count == 0) return Invalid(path + ".catalogRef");
            if (question.Presentation is { } presentation && !CheckPresentation(copy.Catalog, presentation))
                return Invalid(path + ".presentation");
            if (question.RecipientFilters is { Count: > 0 } filters)
            {
                for (var filterIndex = 0; filterIndex < filters.Count; filterIndex++)
                    if (!IsValidAnswerFilter(filters[filterIndex], catalog.Fields, earlier))
                        return Invalid($"{path}.recipientFilters.{filterIndex}");
            }
            if (question is { Type: FormQuestionType.Choice, RowsOf: null }) earlier.Add(question.FieldId, catalogId);
        }

        return Result.Success();
    }

    private static string? FindLogicFailure(FormTemplateQuestion source, FormDraftQuestion question,
        Dictionary<Guid, FormDraftQuestion> byQuestion, Dictionary<Guid, FormTemplateCatalog> catalogs,
        Dictionary<Guid, HashSet<string>> codes)
    {
        var conditions = source.VisibleIf ?? [];
        for (var index = 0; index < conditions.Count; index++)
        {
            var condition = conditions[index];
            if (condition is { FieldId: { } id, Operator: FormConditionOperators.In or FormConditionOperators.AnyOf, Values: { } values }
                && byQuestion.GetValueOrDefault(id)?.CatalogId is { } reference &&
                (!codes.TryGetValue(reference, out var available) || values.Any(value => !available.Contains(FormCatalogItem.NormalizeCode(value)))))
                return $".visibleIf.{index}";
        }
        if (question.Calculation?.Tokens.Any(token => token is
            { Kind: FormFormulaTokenKind.CatalogField, FieldId: { } sourceQuestion, CatalogFieldId: { } fieldId } &&
            (byQuestion.GetValueOrDefault(sourceQuestion)?.CatalogId is not { } catalogId ||
             catalogs.GetValueOrDefault(catalogId)?.Fields.Any(field => field.Id == fieldId &&
                field.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber) != true)) == true)
            return ".calculation";
        return null;
    }

    private static bool IsValidAnswerFilter(FormRecipientFilter filter, IReadOnlyList<FormTemplateCatalogField> fields, Dictionary<Guid, Guid> earlier) =>
        filter.SourceFieldId is { } reference && fields.FirstOrDefault(field => field.Id == filter.FieldId) is
            { Type: FormCatalogFieldType.Catalog, Role: FormCatalogFieldRole.Filter, SourceCatalogRef: { } source } &&
        earlier.TryGetValue(reference, out var answeredWith) && answeredWith == source;

    private static bool CheckPresentation(FormCatalog catalog, FormCatalogPresentation? presentation) =>
        presentation is null || presentation.Title is not null && presentation.Description is not null &&
        catalog.ChangePresentation(presentation).IsSuccess;

    private static ValidationError Rebase(Error error, string fallback, string prefix) =>
        Invalid(error is ValidationError validation && validation.Errors.Keys.FirstOrDefault() is { } path ? prefix + "." + path : fallback);

    private static ValidationError Invalid(string path) => FieldErrors.On(FormTemplateErrors.Invalid, path);

    private static readonly IReadOnlyDictionary<Guid, JsonElement?> EmptyFieldValues = new Dictionary<Guid, JsonElement?>();

    private sealed record ManualCatalog(FormCatalog Catalog, IReadOnlyDictionary<Guid, FormCatalogField> Fields,
        IReadOnlyDictionary<string, CheckedItem> Items, string Path);

    private sealed record CheckedItem(FormCatalogItem Item, IReadOnlyDictionary<Guid, JsonElement?>? Fields, int Index);
}

internal sealed record FormTemplateCatalogCopy(FormCatalog Catalog, IReadOnlyList<FormCatalogItem> Items);
