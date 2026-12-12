using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Presenta datos sellados por la respuesta en el idioma del destinatario, sin incluir respuestas ocultas.</summary>
internal sealed class FormRuleMessageBuilder(IFormReader reader, IFormApprovalReader approvals, FormRecordCardBuilder cards,
    FormPdfPrivacyGuard privacy, DisplayFormatter formatter)
{
    public async Task<FormRuleMessage?> BuildAsync(FormActionContext action, DisplayFormatContext culture, CancellationToken ct)
    {
        var snapshot = (await reader.ListRecordsByIdsAsync([action.Record.Id], ct)).SingleOrDefault();
        if (snapshot is null) return null;
        var card = (await cards.BuildCardsAsync([snapshot], canReadValues: true, culture.Profile.Entry.Code, ct)).Single();
        var reason = action.Execution.Event == FormRuleEvent.Rejected
            ? await approvals.FindRejectionReasonAsync(action.Record.DefinitionId, action.Record.Id, ct)
            : null;
        var values = card.Values!.ToDictionary(value => value.FieldId, value => Format(value, culture));
        var locations = new HashSet<Guid>();

        if (await privacy.AllowsAsync(action.Record.LocationAccountId, ct))
            AddLocations(snapshot, values, locations, culture);
        return new FormRuleMessage(card.FormName, card.DisplayNumber, reason, values, locations);
    }

    private void AddLocations(FormStoredRecordSnapshotRow snapshot, Dictionary<Guid, string> values, HashSet<Guid> locations,
        DisplayFormatContext culture)
    {
        foreach (var point in snapshot.Values.Where(value => value.Type == FormQuestionType.Location
                     && !snapshot.HiddenFieldIds.Contains(value.FieldId)).GroupBy(value => value.FieldId))
        {
            var coordinates = point.OrderBy(value => value.Position).Select(value => value.NumberValue).ToArray();
            if (coordinates.Length is not (2 or 3) || coordinates[0] is not { } latitude || coordinates[1] is not { } longitude) continue;
            var location = FormPdfFieldsPolicy.Location(string.Empty, latitude, longitude,
                coordinates.Length == 3 ? coordinates[2] : null, formatter, culture);
            values[point.Key] = string.Join(Environment.NewLine, location.Values.Append(location.Link!.Address.AbsoluteUri));
            locations.Add(point.Key);
        }
    }

    private string Format(StructuredRecordCardValue value, DisplayFormatContext culture)
    {
        if (value.Type == StructuredQuestionType.Date && value.Value is { } text && FormCatalogValueText.TryParseDate(text, out var date))
            return formatter.FormatDate(date, culture);
        if (value.Values is not { } items)
            return value.Value ?? string.Empty;
        if (value.Type != StructuredQuestionType.Rows)
            return string.Join(" · ", items);
        return string.Join(Environment.NewLine, items.Select((item, index) =>
        {
            var number = formatter.FormatDecimal(index + 1, 0, culture);
            return item.Length == 0 ? number : number + " · " + item;
        }));
    }
}

internal sealed record FormRuleMessage(string FormName, string DisplayNumber, string? Reason, IReadOnlyDictionary<Guid, string> Values,
    IReadOnlySet<Guid> Locations)
{
    public string Render(string template) => FormRuleTextPolicy.Render(template, DisplayNumber, Reason, Values);
    public bool UsesLocation(string? template) => template is not null && FormRuleTextPolicy.Placeholder().Matches(template)
        .Any(match => Guid.TryParse(match.Groups[1].Value, out var field) && Locations.Contains(field));

    public override string ToString() => nameof(FormRuleMessage);
}
