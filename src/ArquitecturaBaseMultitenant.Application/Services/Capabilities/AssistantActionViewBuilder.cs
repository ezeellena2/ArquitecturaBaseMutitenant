using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// Proyecta una acción preparada a la vista común, con los textos y los límites que su área ya declara. Sirve para cualquier acción:
/// si alguna trae un tipo, un nombre o un valor que la vista no sabe mostrar, no se puede confirmar ahí y se deriva a la aplicación.
/// </summary>
public static class AssistantActionViewBuilder
{
    /// <summary>La vista de lo preparado, o <c>null</c> si algo no se puede mostrar entero.</summary>
    public static AssistantActionViewResult? Build(IAssistantActionSource source, AssistantActionPrepared prepared, DateTime expiresAtUtc,
        string? connectionName, Func<string, string, string> message)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(message);
        var action = prepared.Resolution.Action;
        var texts = new Reader(source.Texts, action);
        if (texts.Find("Name") is not { } title) return null;

        var current = prepared.Review.Current.ToLookup(value => value.Field, StringComparer.Ordinal);
        // Al editar se muestra lo que se sabe cómo está, lo propuesto y lo que hay que corregir. Lo demás queda como estaba.
        var visible = prepared.Fields.Where(field => action.Kind == AssistantActionKind.Create || current.Contains(field.Name)
            || prepared.Issues.ContainsKey(field.Name) || prepared.Review.Values.Any(value => value.Field == field.Name)).ToArray();
        var fields = new List<AssistantActionViewField>();
        foreach (var field in visible)
        {
            if (FieldOf(field, field.Name, texts) is not { } shown) return null;
            fields.Add(shown);
        }

        var values = new List<AssistantActionViewValue>();
        foreach (var value in prepared.Review.Values)
        {
            if (visible.SingleOrDefault(field => field.Name == value.Field) is not { } field || !CanShow(field, value)) return null;
            values.Add(new AssistantActionViewValue(value.Field, value.Value)
            {
                FieldName = value.FieldName,
                Label = value.Label,
                Doubt = value.Doubt is null ? null : message(AssistantActionViewIssues.Similar, fields.Single(item => item.Name == value.Field).FieldName),
                Before = value.Before ?? BeforeOf(field, current[value.Field]),
                RowLabels = value.RowLabels,
            });
        }

        var target = prepared.Review.Target;
        var proposal = new AssistantActionViewProposal(action.Id, action.Version, title, ButtonOf(action, texts), EffectOf(action, prepared.Review, texts),
            action.ConfirmIn == AssistantActionConfirmIn.Chat && !prepared.Review.NeedsScreen ? "chat" : "screen", fields, values)
        {
            ExpiresAtUtc = expiresAtUtc,
            ConnectionName = connectionName,
            Target = target is null ? null : new AssistantActionViewTarget(target.Label, target.Detail),
            Details = prepared.Review.Details.Count == 0 ? null : prepared.Review.Details,
        };
        var issues = prepared.Issues.Select(issue => new AssistantActionViewIssue(issue.Value,
            message(issue.Value, fields.SingleOrDefault(field => field.Name == issue.Key)?.FieldName ?? title))
        {
            Field = issue.Key.Length == 0 ? null : issue.Key,
        }).ToArray();
        var view = new AssistantActionView(issues.Length == 0 ? AssistantActionView.Ready : AssistantActionView.NeedsReview)
        {
            Proposal = proposal,
            Issues = issues.Length == 0 ? null : issues,
        };
        return new AssistantActionViewResult(view, ControlsOf(visible, current, prepared.Review.Values));
    }

    /// <summary>El tipo como lo nombra el contrato de la vista, o <c>null</c> si no tiene dibujo.</summary>
    public static string? TypeOf(AssistantActionFieldType type) => type switch
    {
        AssistantActionFieldType.Text => "text",
        AssistantActionFieldType.LongText => "longText",
        AssistantActionFieldType.WholeNumber => "integer",
        AssistantActionFieldType.DecimalNumber => "decimal",
        AssistantActionFieldType.Money => "money",
        AssistantActionFieldType.Date => "date",
        AssistantActionFieldType.Boolean => "boolean",
        AssistantActionFieldType.Email => "email",
        AssistantActionFieldType.Phone => "phone",
        AssistantActionFieldType.TaxId => "taxId",
        AssistantActionFieldType.Choice => "choice",
        AssistantActionFieldType.Choices => "choices",
        AssistantActionFieldType.Record => "record",
        AssistantActionFieldType.Consent => "consent",
        AssistantActionFieldType.Items => "items",
        _ => null,
    };

    private static AssistantActionViewField? FieldOf(AssistantActionField field, string path, Reader texts)
    {
        if (TypeOf(field.Type) is not { } type || (field.Label ?? texts.Find("Field." + path)) is not { Length: > 0 } name) return null;
        List<AssistantActionViewField>? columns = null;
        if (field.Type == AssistantActionFieldType.Items)
        {
            if (field.ItemKey is null || field.ItemFields is not { Count: > 0 }) return null;
            columns = [];
            foreach (var column in field.ItemFields)
            {
                // Un solo nivel, sin listas ni consentimientos adentro de una fila.
                if (column.Type is AssistantActionFieldType.Items or AssistantActionFieldType.Choices or AssistantActionFieldType.Consent
                    || FieldOf(column, $"{path}.{column.Name}", texts) is not { } shown) return null;
                columns.Add(shown);
            }
        }
        return new AssistantActionViewField(field.Name, type, field.Required, name)
        {
            MaxLength = field.MaxLength,
            MaxItems = field.MaxItems,
            Minimum = field.Minimum,
            Maximum = field.Maximum,
            DependsOn = field.DependsOn,
            ItemKey = field.ItemKey,
            ItemFields = columns,
        };
    }

    // La forma que promete el contrato, y el nombre de todo lo que se elige: nunca se muestra un identificador.
    private static bool CanShow(AssistantActionField field, AssistantActionValueView view)
    {
        var value = view.Value;
        switch (field.Type)
        {
            case AssistantActionFieldType.Choice or AssistantActionFieldType.Record:
                return value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(view.Label));
            case AssistantActionFieldType.Choices:
                return OperationOf(value) is AssistantActionInputs.Add or AssistantActionInputs.Remove && value.TryGetProperty("id", out var id)
                    && id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(view.Label);
            case AssistantActionFieldType.Items:
                return CanShowRow(field, view);
            case AssistantActionFieldType.Consent:
                return false;
            case AssistantActionFieldType.Money:
                return value.ValueKind is JsonValueKind.Object or JsonValueKind.Null;
            default:
                return TypeOf(field.Type) is not null && value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Undefined);
        }
    }

    private static bool CanShowRow(AssistantActionField field, AssistantActionValueView view)
    {
        if (!view.Value.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(key.GetString())) return false;
        var hasRow = view.Value.TryGetProperty("row", out var row);
        if (OperationOf(view.Value) is AssistantActionInputs.Remove) return !hasRow && !string.IsNullOrWhiteSpace(view.Label);
        return OperationOf(view.Value) is AssistantActionInputs.Add or AssistantActionInputs.Change && hasRow && row.ValueKind == JsonValueKind.Object
            && row.EnumerateObject().All(cell => field.ItemFields!.SingleOrDefault(column => column.Name == cell.Name) is { } column
                && TypeOf(column.Type) is not null
                && (column.Type is not (AssistantActionFieldType.Choice or AssistantActionFieldType.Record) || cell.Value.ValueKind == JsonValueKind.Null
                    || !string.IsNullOrWhiteSpace(view.RowLabels?.GetValueOrDefault(cell.Name))));
    }

    private static string? OperationOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty("op", out var op) && op.ValueKind == JsonValueKind.String ? op.GetString() : null;

    // El texto de antes de un campo simple, si la fuente sabe cómo está. En una lista lo dice cada operación.
    private static string? BeforeOf(AssistantActionField field, IEnumerable<AssistantActionValueView> current)
    {
        if (field.Type is AssistantActionFieldType.Choices or AssistantActionFieldType.Items || current.SingleOrDefault() is not { } now) return null;
        return now.Label ?? TextOf(now.Value);
    }

    /// <summary>Cómo está hoy un campo, en texto: los nombres de lo elegido o el valor simple. Nada si no se puede decir en una línea.</summary>
    public static string? TextOf(AssistantActionViewControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (control.Selected is { Count: > 0 } selected) return string.Join(", ", selected.Select(option => option.Label));
        return control.Current is { } value ? TextOf(value) : null;
    }

    private static string? TextOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => DisplayFormatter.FormatResource("{0}", CultureInfo.CurrentCulture, value.GetDecimal()),
        _ => null,
    };

    // Lo que se quita figura también como elegido: si no, la vista no podría decir qué se va.
    private static Dictionary<string, AssistantActionViewControl> ControlsOf(IEnumerable<AssistantActionField> fields,
        ILookup<string, AssistantActionValueView> current, IReadOnlyList<AssistantActionValueView> values)
    {
        var controls = new Dictionary<string, AssistantActionViewControl>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (field.Type == AssistantActionFieldType.Choices)
            {
                var chosen = current[field.Name].Concat(values.Where(value => value.Field == field.Name && OperationOf(value.Value) == AssistantActionInputs.Remove))
                    .Select(value => new AssistantActionViewOption(value.Value.GetProperty("id").GetString()!, value.Label!))
                    .DistinctBy(option => option.Value).ToArray();
                if (chosen.Length > 0) controls[field.Name] = new() { Selected = chosen };
            }
            else if (current[field.Name].SingleOrDefault() is { } now && now.Value.ValueKind != JsonValueKind.Null)
                controls[field.Name] = field.Type is AssistantActionFieldType.Choice or AssistantActionFieldType.Record
                    ? new() { Selected = [new(now.Value.GetString()!, now.Label!)] } : new() { Current = now.Value };
        }
        return controls;
    }

    private static string ButtonOf(AssistantActionDefinition action, Reader texts) =>
        texts.Find("Confirm") ?? ActionTexts.View($"Button.{action.Kind}");

    private static string EffectOf(AssistantActionDefinition action, AssistantActionReview review, Reader texts) =>
        review.Effect ?? texts.Find("Effect") ?? (action.Effect == AssistantActionEffect.None ? string.Empty : ActionTexts.View(action.Effect == AssistantActionEffect.SendsMessage ? "Effect.Message" : "Effect.Published"));

    /// <summary>Los textos de una acción en el idioma del pedido, del núcleo o del módulo que la declara.</summary>
    private sealed class Reader(ResourceManager texts, AssistantActionDefinition action)
    {
        internal string? Find(string part) => texts.GetString($"Action.{action.Key}.{part}", CultureInfo.CurrentUICulture);
    }
}
