namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Evalúa visibilidad sobre los valores de las preguntas anteriores de la versión.</summary>
public static class FormConditionEvaluator
{
    public static bool IsVisible(IReadOnlyList<FormRecordCondition> conditions, IReadOnlySet<Guid> hiddenFieldIds,
        IReadOnlyList<FormRecordValue> values, IReadOnlyList<FormRecordFile>? files = null)
    {
        foreach (var condition in conditions)
        {
            if (!Matches(condition, askedInVersion: true, hiddenFieldIds.Contains(condition.FieldId), values, files))
                return false;
        }

        return true;
    }

    /// <summary>Tabla de presencia de la planilla. Una pregunta oculta sigue perteneciendo a la versión.</summary>
    public static bool MatchesPresence(FormRecordConditionOperator @operator, bool askedInVersion, bool wasHidden, bool hasValue)
    {
        var answered = askedInVersion && !wasHidden && hasValue;
        return @operator switch
        {
            FormRecordConditionOperator.Answered => answered,
            FormRecordConditionOperator.Unanswered => !answered,
            FormRecordConditionOperator.NotAsked => !askedInVersion,
            FormRecordConditionOperator.NotShown => askedInVersion && wasHidden,
            _ => false,
        };
    }

    public static bool Matches(FormRecordCondition condition, IReadOnlyList<FormRecordConditionValue> values, bool hasFile)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Any(condition.MatchesValue)
            || MatchesPresence(condition.Operator, askedInVersion: true, wasHidden: false, values.Count != 0 || hasFile);
    }

    public static bool Matches(FormRecordCondition condition, bool askedInVersion, bool wasHidden,
        IReadOnlyList<FormRecordValue> values, IReadOnlyList<FormRecordFile>? files = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (!askedInVersion || wasHidden)
            return MatchesPresence(condition.Operator, askedInVersion, wasHidden, hasValue: false);

        var hasValue = condition.QuestionType is FormQuestionType.Photo or FormQuestionType.Document
            && files?.Any(file => file.FieldId == condition.FieldId) == true;
        foreach (var row in values)
        {
            if (row.FieldId != condition.FieldId) continue;
            hasValue = true;
            if (condition.MatchesRow(row)) return true;
        }

        return MatchesPresence(condition.Operator, askedInVersion, wasHidden, hasValue);
    }
}
