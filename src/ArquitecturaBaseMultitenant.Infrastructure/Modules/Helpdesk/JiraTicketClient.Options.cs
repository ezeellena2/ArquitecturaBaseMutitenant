using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>S5. Solo se usan las opciones ofrecidas en el alta de SOP. Una página incompleta descarta la selección entera.</summary>
internal sealed partial class JiraTicketClient
{
    internal async Task<(IReadOnlyList<RequestClassificationOption> Priorities, IReadOnlyList<RequestClassificationOption> Components)?>
        ReadOptionsAsync(string issueTypeId, DateTime expiresAtUtc, CancellationToken ct)
    {
        if (Jira.ProjectKey != "SOP" || !NumericId(issueTypeId)) return null;
        var path = $"{IssuePath}/createmeta/SOP/issuetypes/{issueTypeId}";
        var fields = new HashSet<string>(StringComparer.Ordinal);
        RequestClassificationOption[]? priorities = null, components = null;
        int? total = null;
        do
        {
            if (clock.GetUtcNow().UtcDateTime >= expiresAtUtc) return null;
            var url = FormattableString.Invariant($"{path}?startAt={fields.Count}&maxResults={PageSize}");
            var page = await GetAsync<CreationPage>(url, ct);
            if (page is null || !MatchesPage(page, fields.Count, issueTypeId)) return null;
            total ??= page.Total;
            if (total != page.Total) return null;
            foreach (var row in page.Fields!)
            {
                if (string.IsNullOrWhiteSpace(row?.FieldId) || !fields.Add(row.FieldId)) return null;
                if (row.FieldId == "components") components = AllowedOptions(row);
                if (row.FieldId == "priority") priorities = AllowedOptions(row);
            }
        } while (fields.Count < total);

        if (components is null || priorities is null) return null;
        for (var i = 0; i < priorities.Length; i++)
        {
            if (clock.GetUtcNow().UtcDateTime >= expiresAtUtc) return null;
            var item = priorities[i];
            var detail = await GetAsync<CreationOption>($"rest/api/3/priority/{item.Id}", ct);
            if (detail is null || detail.Id != item.Id || detail.Name != item.Name) return null;
            priorities[i] = item with { Description = detail.Description };
        }
        return (Array.AsReadOnly(priorities), Array.AsReadOnly(components));
    }

    private static bool MatchesPage(CreationPage page, int start, string issueTypeId) =>
        page is { Total: > 0, MaxResults: > 0, Fields: { Length: > 0 and <= PageSize } rows }
        && page.StartAt == start && rows.Length <= page.MaxResults && rows.Length <= page.Total - start
        && page.ProjectKey is null or "SOP" && (page.IssueTypeId is null || page.IssueTypeId == issueTypeId)
        && (page.IsLast is not { } last || last == (start + rows.Length == page.Total));

    // Los demás campos de la pantalla pueden tener valores de otra forma. No interpretar sus listas.
    private static RequestClassificationOption[]? AllowedOptions(CreationField field)
    {
        if (field.AllowedValues.ValueKind != JsonValueKind.Array || field.AllowedValues.GetArrayLength() is < 1 or > 50)
            return null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<RequestClassificationOption>();
        try
        {
            foreach (var value in field.AllowedValues.EnumerateArray())
            {
                var option = value.Deserialize<CreationOption>(Json);
                if (option?.Id is not { } id || !NumericId(id) || !ids.Add(id) || string.IsNullOrWhiteSpace(option.Name))
                    return null;
                result.Add(new(id, option.Name, option.Description));
            }
        }
        catch (JsonException) { return null; }
        return result.ToArray();
    }

    private sealed record CreationPage(int? StartAt, int? Total, int? MaxResults, bool? IsLast,
        CreationField?[]? Fields, string? ProjectKey, string? IssueTypeId);
    private sealed record CreationField(string? FieldId, JsonElement AllowedValues);
    private sealed record CreationOption(string? Id, string? Name, string? Description);
}
