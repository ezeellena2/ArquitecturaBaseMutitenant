using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Arma la misma fila para la ficha y la lista, sin sumar avisos de la cola a los objetos que los originaron.</summary>
internal sealed class WorkSummaryBuilder(IStuckWorkReader reader, IEnumerable<IWorkBacklogReader> sources,
    TimeProvider clock) : IWorkSummaryReader
{
    public async Task<StuckWorkResponse> ReadAsync(CancellationToken ct)
    {
        var window = StuckWorkPolicy.Window(clock.GetUtcNow().UtcDateTime);
        var work = await reader.ReadAsync(window, ct);
        var backlogs = new Dictionary<string, WorkBacklogRow>(StringComparer.Ordinal);
        // Las consultas comparten el contexto. Si falla alguna, no hay resumen confiable.
        foreach (var source in sources)
        {
            var row = await source.ReadAsync(window, ct);
            backlogs.Add(row.Key, row);
        }

        var older = work.Messages.Where(row => row.Older && backlogs.GetValueOrDefault(row.Function.Key) is not { Older: > 0 })
            .Sum(row => (long)row.Items)
            + backlogs.Values.Sum(row => (long)row.Older);
        var current = work.Messages.Where(row => !row.Older).ToLookup(row => row.Function.Key, StringComparer.Ordinal);
        var functions = work.Functions.Select(entry =>
            Build(entry, current[entry.Function.Key].ToArray(), backlogs.GetValueOrDefault(entry.Function.Key), window))
            .OrderBy(row => row.Priority ?? int.MaxValue)
            .ThenBy(row => row.Response.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Response.Key, StringComparer.Ordinal).ToArray();
        return new(window.NowUtc, functions.Count(row => row.Priority.HasValue), functions.FirstOrDefault().Priority,
            StuckWorkPolicy.Cap(older), older > window.Limit, [.. functions.Select(row => row.Response)]);
    }

    private static (int? Priority, WorkFunctionResponse Response) Build(WorkFunctionRow entry, PendingMessageRow[] messages,
        WorkBacklogRow? backlog, StuckWorkWindow window)
    {
        var function = entry.Function;
        string Text(string field) => function.Texts.GetString($"WorkFunction.{function.Key}.{field}", CultureInfo.CurrentUICulture)!;

        var groups = messages.GroupBy(row => WorkStatePolicy.Dispatch(row.Kind))
            .OrderBy(group => WorkStatePolicy.Severity(group.Key))
            .Select(group =>
            {
                var count = group.Sum(row => (long)row.Items);
                return new WorkBreakdownResponse(group.Key, StuckWorkPolicy.Cap(count), count > window.Limit,
                    group.Min(row => row.SinceUtc));
            }).ToArray();
        var state = groups.FirstOrDefault()?.State ?? WorkState.UpToDate;
        long items = messages.Sum(row => (long)row.Items);
        var sinceUtc = groups.Min(row => row.SinceUtc);
        var organizations = messages.Length == 0 ? 0 : messages[0].Organizations;
        int? people = null;
        if (backlog is { Items: > 0 })
        {
            if (WorkStatePolicy.Severity(state) > WorkStatePolicy.Severity(WorkState.Late)) state = WorkState.Late;
            items = backlog.Items;
            organizations = backlog.Organizations;
            people = backlog.People;
            sinceUtc = backlog.SinceUtc;
            groups = [new(state, StuckWorkPolicy.Cap(items), items > window.Limit, sinceUtc)];
        }

        var priority = WorkStatePolicy.Priority(state, sinceUtc, window.NowUtc, function.Noticed);
        var unit = items == 1 ? "UnitOne" : "Unit";
        var queueOnly = backlog is { Items: 0 } && items > 0;
        string Advice(string field) => state switch
        {
            WorkState.UpToDate => Common(field),
            WorkState.Retrying when priority is null => Common($"Retrying{field}"),
            _ => Text(field)
        };
        var response = new WorkFunctionResponse(function.Key, Text("Name"), Text("Includes"), Text("Measurement"),
            state, priority.HasValue, function.Noticed, sinceUtc, StuckWorkPolicy.Cap(items),
            queueOnly ? Common(unit) : Text(unit), items > window.Limit,
            StuckWorkPolicy.Known(organizations), StuckWorkPolicy.Known(people),
            Advice("Meanwhile"), Advice("NextStep"), groups, entry.Jobs,
            people > window.Limit, organizations > window.Limit);
        return (priority, response);
    }

    private static string Common(string field) => WorkTexts.ResourceManager.GetString($"StuckWork.{field}", CultureInfo.CurrentUICulture)!;
}
