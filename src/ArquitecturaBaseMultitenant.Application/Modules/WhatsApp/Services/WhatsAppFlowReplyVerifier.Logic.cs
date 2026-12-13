using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowReplyVerifier
{
    private static WhatsAppFlowReplyVerification VerifyLogic(JsonElement root, WhatsAppFlowFieldMap map,
        LogicReplyFields fields, string culture, Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offers,
        Guid? retainedDocumentFieldId)
    {
        if (VerifyLogicWireKeys(root, map.Rows, fields) is { } wireError) return wireError;

        var captured = new List<StructuredCapturedValue>(fields.Root.Count);
        var invalid = new HashSet<Guid>();
        foreach (var entry in fields.Root.Values.Where(entry => !StructuredAnswerRules.IsFileType(entry.Type)))
        {
            var raw = root.TryGetProperty(entry.Key, out var value) ? (JsonElement?)value : null;
            if (VerifyField(entry, raw, culture, offers, captured) is not { } error) continue;
            if (entry.VisibleIf is not { Count: > 0 }) return error;
            // Formularios usa la definición sellada para ignorar este error si la pregunta estaba oculta.
            invalid.Add(entry.FieldId);
        }

        if (VerifyRows(root, map.Rows, fields, culture, offers, out var rows) is { } rowsError) return rowsError;
        var files = map.MaxFileBytes is not null ? new List<WhatsAppFlowFileReference>() : null;
        if (files is not null && VerifyLogicFiles(root, fields.Root, captured, files, retainedDocumentFieldId) is { } fileError) return fileError;
        return WhatsAppFlowReplyVerification.Verified(captured, files, map.MaxFileBytes) with
        {
            Rows = rows,
            InvalidFieldIds = invalid,
        };
    }

    private static WhatsAppFlowReplyVerification? VerifyLogicFiles(JsonElement root, Dictionary<Guid, WhatsAppFlowFieldEntry> fields,
        List<StructuredCapturedValue> captured, List<WhatsAppFlowFileReference> files, Guid? retainedDocumentFieldId)
    {
        foreach (var entry in fields.Values.Where(entry => StructuredAnswerRules.IsFileType(entry.Type)))
        {
            // Un adjunto oculto no genera una descarga, aun si el canal mandó sus metadatos al volver atrás.
            if (!VisibleBeforeDownload(entry, fields, captured)) continue;
            var raw = root.TryGetProperty(entry.Key, out var value) ? (JsonElement?)value : null;
            if (VerifyFileField(entry, raw, files, retainedDocumentFieldId == entry.FieldId) is { } error) return error;
        }
        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyLogicWireKeys(JsonElement root, WhatsAppFlowRowsMap? rows, LogicReplyFields fields)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (!seen.Add(property.Name)) return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
            if (property.Name is FlowTokenProperty or "version" or "screen" || fields.Keys.Contains(property.Name)) continue;
            if (rows is not null
                && WhatsAppFlowBuilder.TryReadWireFieldKey(property.Name, out var field, out var row, maximumRow: 99)
                && row > rows.MaxRows && (field == rows.FieldId || fields.RowFieldIds.Contains(field)))
                return InvalidRows(rows.FieldId, fields.MarkerLabel);

            return WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.InvalidResponseCode);
        }

        return null;
    }

    private static WhatsAppFlowReplyVerification? VerifyRows(JsonElement root, WhatsAppFlowRowsMap? block, LogicReplyFields fields,
        string culture, Dictionary<Guid, Dictionary<string, WhatsAppStoredOfferedOption>> offers, out StructuredCapturedRows? rows)
    {
        rows = null;
        if (block is null) return null;
        var items = new List<IReadOnlyList<StructuredCapturedValue>>(block.MaxRows);
        if (block.MinRows == 0)
        {
            var start = ReadDecision(root, block.FieldId, 0);
            if (start is null) return InvalidRows(block.FieldId, fields.MarkerLabel);
            if (!start.Value)
            {
                rows = new StructuredCapturedRows(block.FieldId, items);
                return null;
            }
        }

        for (var row = 1; row <= block.MaxRows; row++)
        {
            var itemFields = fields.Items.GetValueOrDefault(row) ?? [];
            var values = new List<StructuredCapturedValue>(itemFields.Count);
            foreach (var field in itemFields)
            {
                var raw = root.TryGetProperty(field.Key, out var value) ? (JsonElement?)value : null;
                // Un motivo propio (número ambiguo, correo inválido) se conserva, como en la captura web.
                if (VerifyField(field, raw, culture, offers, values) is { } failure)
                    return failure.ErrorCode == StructuredAnswerRules.InvalidResponseCode ? InvalidRows(field.FieldId, field.Label) : failure;
            }

            items.Add(values);
            if (!RowsAskNext(block, row)) continue;
            var more = ReadDecision(root, block.FieldId, row);
            if (more is null) return InvalidRows(block.FieldId, fields.MarkerLabel);
            if (!more.Value) break;
        }

        rows = new StructuredCapturedRows(block.FieldId, items);
        return null;
    }

    private static bool? ReadDecision(JsonElement root, Guid blockFieldId, int row)
    {
        var key = WhatsAppFlowBuilder.RowWireKey(WhatsAppFlowBuilder.FieldKey(blockFieldId), row);
        return root.TryGetProperty(key, out var raw) ? ReadYesNo(raw) : null;
    }

    private static bool RowsAskNext(WhatsAppFlowRowsMap block, int row) =>
        row < block.MaxRows && row >= Math.Max(block.MinRows, 1);

    private static WhatsAppFlowReplyVerification InvalidRows(Guid fieldId, string? label) =>
        WhatsAppFlowReplyVerification.Rejected(StructuredAnswerRules.RowsInvalidCode, fieldId, label);

    private static LogicReplyFields? ReadLogicFields(WhatsAppFlowFieldMap map)
    {
        var block = map.Rows;
        if (map.Fields.Count > WhatsAppFlowLimits.MaxLogicResponseFields
            || (block is not null && (block.FieldId == Guid.Empty || block.MinRows < 0
                || block.MaxRows is < 1 or > StructuredAnswerRules.MaxItemsPerFlow || block.MinRows > block.MaxRows)))
            return null;

        var fields = new LogicReplyFields();
        foreach (var entry in map.Fields)
        {
            if (!WhatsAppFlowBuilder.TryReadWireFieldKey(entry.Key, out var fieldId, out var row)
                || entry.FieldId != fieldId || !fields.Keys.Add(entry.Key)
                || entry.Type is StructuredQuestionType.Calculation or StructuredQuestionType.Rows) return null;
            if (row is not int ordinal)
            {
                if (block?.FieldId == fieldId || !fields.Root.TryAdd(fieldId, entry)) return null;
            }
            else if (block is null || ordinal > block.MaxRows || !AddRowField(fields, block, ordinal, entry))
            {
                return null;
            }
        }

        if (fields.RowFieldIds.Overlaps(fields.Root.Keys) || !RootConditionsHaveSources(fields.Root)
            || (block is not null && !HasRequiredMarkers(block, fields.Keys)))
            return null;
        return fields;
    }

    private static bool RootConditionsHaveSources(Dictionary<Guid, WhatsAppFlowFieldEntry> entries)
    {
        var earlier = new HashSet<Guid>();
        foreach (var entry in entries.Values)
        {
            if (entry.VisibleIf is { } conditions && conditions.Any(condition => condition is null
                || condition.Values is null || !earlier.Contains(condition.FieldId))) return false;
            earlier.Add(entry.FieldId);
        }
        return true;
    }

    private static bool AddRowField(LogicReplyFields fields, WhatsAppFlowRowsMap block, int ordinal, WhatsAppFlowFieldEntry entry)
    {
        if (entry.VisibleIf is { Count: > 0 }) return false;
        if (entry.FieldId == block.FieldId)
        {
            fields.MarkerLabel ??= entry.Label;
            return entry.Type == StructuredQuestionType.YesNo && entry.Required
                && (ordinal == 0 ? block.MinRows == 0 : RowsAskNext(block, ordinal));
        }
        if (ordinal == 0 || StructuredAnswerRules.IsFileType(entry.Type) || entry.Type is StructuredQuestionType.MultiChoice or StructuredQuestionType.Email)
            return false;
        if (!fields.Items.TryGetValue(ordinal, out var item))
        {
            item = [];
            fields.Items.Add(ordinal, item);
        }
        item.Add(entry);
        fields.RowFieldIds.Add(entry.FieldId);
        return true;
    }

    private static bool HasRequiredMarkers(WhatsAppFlowRowsMap block, HashSet<string> keys)
    {
        var blockKey = WhatsAppFlowBuilder.FieldKey(block.FieldId);
        for (var row = 0; row < block.MaxRows; row++)
        {
            if ((row == 0 ? block.MinRows == 0 : RowsAskNext(block, row)) && !keys.Contains(WhatsAppFlowBuilder.RowWireKey(blockKey, row)))
                return false;
        }
        return true;
    }

    private static bool VisibleBeforeDownload(WhatsAppFlowFieldEntry entry, Dictionary<Guid, WhatsAppFlowFieldEntry> fields,
        List<StructuredCapturedValue> captured, int remaining = 3)
    {
        if (entry.VisibleIf is not { Count: > 0 } conditions) return true;
        if (remaining == 0) return false;
        foreach (var condition in conditions)
        {
            if (condition is null || condition.Values is null || !fields.TryGetValue(condition.FieldId, out var source)) return false;
            var answer = VisibleBeforeDownload(source, fields, captured, remaining - 1)
                ? captured.Find(value => value.FieldId == condition.FieldId)
                : null;
            if (!MatchesDownloadGate(condition, answer)) return false;
        }
        return true;
    }

    private static bool MatchesDownloadGate(StructuredFormCondition condition, StructuredCapturedValue? answer) =>
        condition.Operator switch
        {
            "answered" => answer is not null,
            "unanswered" => answer is null,
            "in" when answer?.Bool is bool value => condition.Values.Contains(value ? "true" : "false", StringComparer.Ordinal),
            "in" when answer?.Choices is { } choices => condition.Values.Any(selected =>
                Guid.TryParse(selected, out var id) && choices.Any(choice => choice.ChoiceId == id)),
            "equals" when answer?.Date is { } date && condition.Values.Count == 1 =>
                DateOnly.TryParseExact(condition.Values[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expected)
                && date == expected,
            _ => false,
        };

    private sealed class LogicReplyFields
    {
        public Dictionary<Guid, WhatsAppFlowFieldEntry> Root { get; } = [];
        public Dictionary<int, List<WhatsAppFlowFieldEntry>> Items { get; } = [];
        public HashSet<string> Keys { get; } = new(StringComparer.Ordinal);
        public HashSet<Guid> RowFieldIds { get; } = [];
        public string? MarkerLabel { get; set; }
    }
}
