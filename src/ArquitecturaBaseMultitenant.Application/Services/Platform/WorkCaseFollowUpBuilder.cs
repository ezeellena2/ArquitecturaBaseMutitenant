using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Arma el seguimiento de un caso: si alguien lo mira, si es quien consulta, y qué se comprobó. El nombre queda solo en Auditoría.</summary>
internal sealed class WorkCaseFollowUpBuilder(IWorkCaseFollowUpRepository followUps, ICurrentUser currentUser)
{
    internal const string FilesFunction = "files";

    internal async Task<(WorkCaseFollowUpResponse Response, IReadOnlyList<WorkCaseStepResponse> History)> FindAsync(
        Guid? tenantId, WorkCaseRow row, CancellationToken ct)
    {
        var followUp = await followUps.FindAsync(tenantId, row.FunctionKey, row.Id, ct);
        var history = new List<WorkCaseStepResponse>();
        if (followUp?.TakenAtUtc is { } taken) history.Add(new(taken, Text("Taken")));
        if (followUp?.ResolvedAtUtc is { } resolved) history.Add(new(resolved, Text(followUp.Outcome!.Value.ToString())));
        return (await ResponseAsync(followUp, ct), history);
    }

    internal async Task<WorkCaseFollowUpResponse> ResponseAsync(WorkCaseFollowUp? followUp, CancellationToken ct) =>
        new(followUp?.Revision ?? 0, followUp?.TakenEventId is not null, await IsMineAsync(followUp, ct), followUp?.TakenAtUtc,
            followUp?.Outcome, followUp?.ResolvedAtUtc);

    internal async Task<bool> IsMineAsync(WorkCaseFollowUp? followUp, CancellationToken ct) =>
        followUp?.TakenEventId is { } eventId && await followUps.FindHolderAsync(eventId, ct) == currentUser.UserId;

    internal static IReadOnlyList<WorkCaseAction> Actions(WorkCaseRow row, WorkCaseFollowUpResponse followUp)
    {
        var actions = new List<WorkCaseAction>();
        if (!followUp.Mine) actions.Add(WorkCaseAction.Take);
        else
        {
            actions.Add(WorkCaseAction.Release);
            if (row.State == WorkState.Review) actions.Add(WorkCaseAction.Reconcile);
        }
        if (row.FunctionKey == FilesFunction) actions.Add(WorkCaseAction.Recover);
        return actions;
    }

    private static string Text(string key) => WorkTexts.ResourceManager.GetString("WorkCase." + key, CultureInfo.CurrentUICulture)!;
}
