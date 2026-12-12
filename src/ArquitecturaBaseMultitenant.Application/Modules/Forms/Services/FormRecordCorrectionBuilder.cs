using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordCorrectionBuilder(IFormRecordReader records, FormRecordQueryResolver schemas, FormEntryOptionsResolver options,
    FormOfferBuilder offers)
{
    internal async Task<Result<FormRecordCorrectionResponse>> DescribeAsync(FormRecordCorrectionTarget target, CancellationToken ct)
    {
        var original = target.Original;
        var ownId = target.Own ? target.ActorId : (Guid?)null;
        if (await schemas.LoadSchemaAsync(original.DefinitionId, ct, ownId) is not { } schema) return FormDefinitionErrors.NotFound;
        var query = await schemas.DecideAsync(schema, filters: null, sort: null, zoneWanted: false, ct);
        if (query.IsFailure) return query.Error;
        if (await records.FindAsync(query.Value.Query, original.Id, ct) is not { } detail) return FormRecordErrors.NotFound;
        if (detail.Version != original.Version)
        {
            // Volvemos a la lectura si la respuesta cambió entre autorizarla y proyectar sus valores.
            return FormRecordErrors.NotCorrectable;
        }

        var previous = schema.VersionsById[original.VersionId].Questions;
        var active = FormDraft.QuestionsFromJson(target.Published.QuestionsJson);
        var values = FormRecordRowBuilder.BuildValues(schema, original.VersionId, detail.Values, detail.Files,
            detail.Record.HiddenFieldIds, detail.ItemValues);
        var compatible = Compatible(previous, active);
        var answers = MoveValues(values, active.Where(question => question.RowsOf is null && question.Type != FormQuestionType.Rows), compatible);
        var rows = MoveRows(values, active, compatible);
        var retained = await offers.FindRetainedChoicesAsync(active, answers, rows, target.Respondent, ct);
        var attachments = CompatibleAttachments(previous, active);
        var entry = await options.DescribeAsync(target.Published, target.Respondent, ct);
        return new FormRecordCorrectionResponse(entry.VersionId, entry.VersionNumber, entry.Name, entry.SubmitLabel, entry.MaxFileBytes,
            entry.Questions, entry.Titles, FilterChoices(answers, retained),
            [.. rows.Select(row => new FormRecordItemResponse(row.Position, FilterChoices(row.Values, retained)))],
            [.. detail.Files.Where(file => attachments.Contains(file.FieldId)).OrderBy(file => file.FieldId).ThenBy(file => file.Position)
                .Select(file => file.ToResponse())], detail.Version);
    }

    internal static HashSet<Guid> CompatibleAttachments(IReadOnlyList<FormDraftQuestion> previous, IReadOnlyList<FormDraftQuestion> active) =>
        Compatible(previous, active.Where(question => question.RowsOf is null && question.Type is FormQuestionType.Photo or FormQuestionType.Document));

    private static HashSet<Guid> Compatible(IReadOnlyList<FormDraftQuestion> previous, IEnumerable<FormDraftQuestion> active)
    {
        var old = previous.ToDictionary(question => question.FieldId);
        return active.Where(question => old.TryGetValue(question.FieldId, out var existing) && question.Type == existing.Type
                && question.RowsOf == existing.RowsOf && question.CatalogId == existing.CatalogId)
            .Select(question => question.FieldId).ToHashSet();
    }

    private static FormRecordItemResponse[] MoveRows(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values,
        IReadOnlyList<FormDraftQuestion> active, HashSet<Guid> compatible)
    {
        if (active.SingleOrDefault(question => question.Type == FormQuestionType.Rows) is not { } block || !compatible.Contains(block.FieldId)
            || values.GetValueOrDefault(block.FieldId) is not FormRecordRowsValueResponse { Rows: { } rows }) return [];

        var children = active.Where(question => question.RowsOf == block.FieldId).ToArray();
        return [.. rows.Select(row => new FormRecordItemResponse(row.Position, MoveValues(row.Values, children, compatible)))];
    }

    private static Dictionary<Guid, FormRecordValueResponse?> MoveValues(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values,
        IEnumerable<FormDraftQuestion> questions, HashSet<Guid> compatible) =>
        questions.ToDictionary(question => question.FieldId, question => compatible.Contains(question.FieldId)
            ? MoveValue(question, values.GetValueOrDefault(question.FieldId)) : null);

    private static FormRecordValueResponse? MoveValue(FormDraftQuestion question, FormRecordValueResponse? value)
    {
        if (value is FormRecordHiddenValueResponse or FormRecordFilesValueResponse) return null;
        if (question.CatalogId is not null || value is not FormRecordChoicesValueResponse choices) return value;
        var allowed = question.Options.Select(option => option.ChoiceId).ToHashSet();
        var retained = choices.Choices.Where(choice => allowed.Contains(choice.Id)).ToArray();
        return retained.Length == 0 ? null : new FormRecordChoicesValueResponse(retained);
    }

    private static Dictionary<Guid, FormRecordValueResponse?> FilterChoices(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values,
        Dictionary<Guid, HashSet<Guid>> retained) => values.ToDictionary(pair => pair.Key, pair =>
        retained.TryGetValue(pair.Key, out var allowed) && pair.Value is FormRecordChoicesValueResponse choices
            ? FilterChoices(choices, allowed) : pair.Value);

    private static FormRecordChoicesValueResponse? FilterChoices(FormRecordChoicesValueResponse choices, HashSet<Guid> allowed)
    {
        var kept = choices.Choices.Where(choice => allowed.Contains(choice.Id)).ToArray();
        return kept.Length == 0 ? null : new FormRecordChoicesValueResponse(kept);
    }
}
