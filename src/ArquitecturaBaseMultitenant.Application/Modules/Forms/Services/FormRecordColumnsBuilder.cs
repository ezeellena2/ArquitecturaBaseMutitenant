using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Construye el esquema inmutable de columnas y subcolumnas de respuestas de un formulario una vez por pedido (E15, B3, precisión 1,
/// decisión 264 y F15): fija las versiones hasta la activa, deserializa <c>QuestionsJson</c> una sola vez por versión y nunca escribe.
/// Cada subcolumna trae el papel del campo en el catálogo (E16, precisión 10): la planilla oculta por defecto las de un filtro, y la
/// de un campo que el catálogo ya no tiene es un dato.
/// </summary>
internal static class FormRecordColumnsBuilder
{
    public static string QuestionColumnKey(Guid fieldId) => $"field:{fieldId:D}";

    public static string SubcolumnKey(Guid fieldId, string catalogFieldKey) => $"field:{fieldId:D}:{catalogFieldKey}";

    public static string SubcolumnLabel(string questionLabel, string catalogFieldName) => $"{questionLabel} · {catalogFieldName}";

    public static bool IsSortableQuestion(FormQuestionType type) => type is not
        (FormQuestionType.MultiChoice or FormQuestionType.Photo or FormQuestionType.Document or FormQuestionType.Rows);

    /// <summary>Los decimales con que se muestra una pregunta de número (cero si no los dice); <c>null</c> en las demás.</summary>
    public static int? DecimalsOf(FormDraftQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return question.Type switch
        {
            FormQuestionType.Number => question.Decimals ?? 0,
            FormQuestionType.Calculation => question.Calculation?.Decimals,
            _ => null,
        };
    }

    public static FormRecordSchema Build(
        FormRecordSchemaSourceRow source,
        Func<string, IReadOnlyList<FormDraftQuestion>>? deserializeQuestions = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var readQuestions = deserializeQuestions ?? FormDraft.QuestionsFromJson;

        if (source.ActiveVersionId is not { } activeVersionId)
        {
            return EmptySchema(source);
        }

        var activeSnapshot = source.PublishedVersions.FirstOrDefault(v => v.Id == activeVersionId);
        if (activeSnapshot is null)
        {
            return EmptySchema(source);
        }

        var seenVersionIds = new HashSet<Guid>();
        var snapshots = source.PublishedVersions
            .Where(v => v.Number <= activeSnapshot.Number && seenVersionIds.Add(v.Id))
            .OrderByDescending(v => v.Number)
            .ThenByDescending(v => v.Id)
            .ToArray();

        var parsedVersions = new List<FormRecordParsedVersion>(snapshots.Length);
        var askedInByFieldId = new Dictionary<Guid, HashSet<Guid>>();
        var versionIds = new HashSet<Guid>(snapshots.Length);
        var versionIdsByNumber = new Dictionary<int, Guid>(snapshots.Length);
        var versionsById = new Dictionary<Guid, FormRecordParsedVersion>(snapshots.Length);
        var versionNumbers = new int[snapshots.Length];

        for (var i = 0; i < snapshots.Length; i++)
        {
            var snapshot = snapshots[i];
            var questions = readQuestions(snapshot.QuestionsJson);
            var fieldSet = new HashSet<Guid>(questions.Count);
            foreach (var question in questions)
            {
                fieldSet.Add(question.FieldId);
                if (!askedInByFieldId.TryGetValue(question.FieldId, out var versionsSet))
                {
                    versionsSet = [];
                    askedInByFieldId[question.FieldId] = versionsSet;
                }

                versionsSet.Add(snapshot.Id);
            }

            var parsed = new FormRecordParsedVersion(snapshot.Id, snapshot.Number, snapshot.Name, questions, fieldSet);
            parsedVersions.Add(parsed);
            versionIds.Add(snapshot.Id);
            versionIdsByNumber[snapshot.Number] = snapshot.Id;
            versionsById[snapshot.Id] = parsed;
            versionNumbers[i] = snapshot.Number;
        }

        var activeParsed = versionsById[activeVersionId];
        var sealedByQuestion = source.SealedCatalogFields
            .GroupBy(f => f.FieldId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<FormRecordSealedCatalogFieldRow>)[.. g
                    .OrderBy(f => f.Position)
                    .ThenBy(f => f.Key, StringComparer.Ordinal)
                    .ThenBy(f => f.CatalogFieldId)]);

        var orderedQuestions = new List<(FormDraftQuestion Question, bool Retired)>(activeParsed.Questions.Count);
        var seenQuestionIds = new HashSet<Guid>();

        foreach (var question in activeParsed.Questions)
        {
            if (seenQuestionIds.Add(question.FieldId))
            {
                orderedQuestions.Add((question, Retired: false));
            }
        }

        foreach (var version in parsedVersions)
        {
            if (version.Id == activeVersionId) continue;
            foreach (var question in version.Questions)
            {
                if (seenQuestionIds.Add(question.FieldId))
                {
                    orderedQuestions.Add((question, Retired: true));
                }
            }
        }

        var columnParts = new List<(Guid? RowsOf, FormRecordColumnResponse Column)>(orderedQuestions.Count);
        var schemaQuestions = new List<FormRecordSchemaQuestion>(orderedQuestions.Count);
        var questionsById = new Dictionary<Guid, FormRecordSchemaQuestion>(orderedQuestions.Count);
        var subcolumnsById = new Dictionary<(Guid FieldId, Guid CatalogFieldId), FormRecordSchemaSubcolumn>();
        var searchLabels = new List<string>();
        var seenSearchLabels = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (question, retired) in orderedQuestions)
        {
            var sortable = question.RowsOf is null && IsSortableQuestion(question.Type);
            var decimals = DecimalsOf(question);
            var columnKey = QuestionColumnKey(question.FieldId);
            var subcolumns = BuildSubcolumns(question, retired, sortable, source.CatalogsById, sealedByQuestion);

            columnParts.Add((question.RowsOf, new FormRecordColumnResponse(
                columnKey,
                question.FieldId,
                question.Label,
                question.Type,
                retired,
                sortable,
                decimals,
                CatalogField: null)
            { Currency = question.Calculation?.Currency }));

            foreach (var sub in subcolumns)
            {
                columnParts.Add((question.RowsOf, new FormRecordColumnResponse(
                    sub.ColumnKey,
                    sub.FieldId,
                    sub.Label,
                    question.Type,
                    sub.Retired,
                    sub.Sortable,
                    Decimals: null,
                    new FormRecordCatalogFieldResponse(sub.CatalogFieldId, sub.Key, sub.Name, sub.Role))));
                subcolumnsById[(sub.FieldId, sub.CatalogFieldId)] = sub;
            }

            if (question.Type == FormQuestionType.LongText && seenSearchLabels.Add(question.Label))
            {
                searchLabels.Add(question.Label);
            }

            var schemaQuestion = new FormRecordSchemaQuestion(
                columnKey,
                question.FieldId,
                question.Label,
                question.Type,
                retired,
                sortable,
                decimals,
                question.CatalogId,
                askedInByFieldId[question.FieldId],
                subcolumns)
            { RowsOf = question.RowsOf, Currency = question.Calculation?.Currency };
            schemaQuestions.Add(schemaQuestion);
            questionsById[question.FieldId] = schemaQuestion;
        }

        var itemColumns = columnParts.Where(part => part.RowsOf.HasValue).ToLookup(part => part.RowsOf!.Value, part => part.Column);
        var columns = columnParts.Where(part => !part.RowsOf.HasValue).Select(part => part.Column.Type == FormQuestionType.Rows
            ? part.Column with { Questions = [.. itemColumns[part.Column.FieldId]] }
            : part.Column).ToArray();
        var response = new FormRecordColumnsResponse(
            activeParsed.Name,
            source.Prefix,
            activeParsed.Number,
            columns,
            versionNumbers,
            searchLabels)
        {
            CanLoad = FormAvailabilityPolicy.IsAvailable(source.ActiveVersionId, source.DeactivatedAtUtc)
                && source.ActiveAudience is FormAudience.Employees or FormAudience.Both,
            DeactivatedAtUtc = source.DeactivatedAtUtc,
            Approvals = source.Approvals ? true : null,
        };

        return new FormRecordSchema(
            source.DefinitionId,
            response,
            parsedVersions,
            versionIds,
            versionIdsByNumber,
            versionsById,
            schemaQuestions,
            questionsById,
            subcolumnsById,
            source.CatalogsById);
    }

    private static List<FormRecordSchemaSubcolumn> BuildSubcolumns(
        FormDraftQuestion question,
        bool questionRetired,
        bool questionSortable,
        IReadOnlyDictionary<Guid, FormRecordCatalogSummaryRow> catalogsById,
        Dictionary<Guid, IReadOnlyList<FormRecordSealedCatalogFieldRow>> sealedByQuestion)
    {
        if (question.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice))
        {
            return [];
        }

        var result = new List<FormRecordSchemaSubcolumn>();
        var seenCatalogFieldIds = new HashSet<Guid>();
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var hasCatalogLoaded = false;

        if (question.CatalogId is { } catalogId && catalogsById.TryGetValue(catalogId, out var catalogSummary))
        {
            hasCatalogLoaded = true;
            foreach (var field in catalogSummary.Fields.OrderBy(f => f.Position))
            {
                if (!seenCatalogFieldIds.Add(field.Id) || !seenKeys.Add(field.Key)) continue;
                result.Add(new FormRecordSchemaSubcolumn(
                    SubcolumnKey(question.FieldId, field.Key),
                    question.FieldId,
                    field.Id,
                    field.Key,
                    field.Name,
                    SubcolumnLabel(question.Label, field.Name),
                    field.Type,
                    Retired: questionRetired || !field.IsActive,
                    Sortable: questionSortable,
                    field.Role));
            }
        }

        if (sealedByQuestion.TryGetValue(question.FieldId, out var sealedFields))
        {
            foreach (var sealedField in sealedFields)
            {
                if (!seenCatalogFieldIds.Add(sealedField.CatalogFieldId) || !seenKeys.Add(sealedField.Key)) continue;
                result.Add(new FormRecordSchemaSubcolumn(
                    SubcolumnKey(question.FieldId, sealedField.Key),
                    question.FieldId,
                    sealedField.CatalogFieldId,
                    sealedField.Key,
                    sealedField.Name,
                    SubcolumnLabel(question.Label, sealedField.Name),
                    sealedField.Type,
                    Retired: questionRetired || hasCatalogLoaded,
                    Sortable: questionSortable));
            }
        }

        return result;
    }

    private static FormRecordSchema EmptySchema(FormRecordSchemaSourceRow source) =>
        new(
            source.DefinitionId,
            new FormRecordColumnsResponse(source.DraftName, source.Prefix, ActiveVersionNumber: null, [], [], []),
            [],
            new HashSet<Guid>(),
            new Dictionary<int, Guid>(),
            new Dictionary<Guid, FormRecordParsedVersion>(),
            [],
            new Dictionary<Guid, FormRecordSchemaQuestion>(),
            new Dictionary<(Guid FieldId, Guid CatalogFieldId), FormRecordSchemaSubcolumn>(),
            source.CatalogsById);
}
