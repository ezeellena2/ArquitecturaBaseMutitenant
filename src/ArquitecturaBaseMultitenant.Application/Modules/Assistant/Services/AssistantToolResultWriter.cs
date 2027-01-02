using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Guarda lo que una herramienta del turno deja con el mensaje del asistente, adentro de la transacción que ata sus sujetos: la
/// propuesta aceptada de <c>propose_action</c> (ADR 0068 §8, con <see cref="AssistantProposalWriter"/>) o el reporte aceptado de
/// <c>report</c> (ADR 0074, pilar 2). Uno de cada clase por turno; el reporte nunca guarda filas ni nombres.
/// </summary>
internal sealed class AssistantToolResultWriter(AssistantProposalWriter proposals, IAssistantReportRepository reports, ICurrentUser user,
    TimeProvider clock)
{
    // El proveedor puede leer texto externo después de proponer, incluso dentro de una misma ronda.
    private Guid? _pendingActionTurn;

    /// <summary>Lo que hay que guardar de <paramref name="execution"/>, o null si no deja nada.</summary>
    internal Func<IAssistantTurn, CancellationToken, Task<Result>>? SaveOf(AssistantToolExecution execution, bool needsScreen)
    {
        ArgumentNullException.ThrowIfNull(execution);
        if (execution.Action is { Outcome: AssistantActionToolData.Accepted } accepted)
            return (turn, ct) => SaveActionAsync(turn, accepted, needsScreen, ct);
        var other = SaveOther(execution);
        if (!needsScreen || _pendingActionTurn is null) return other;
        return async (turn, ct) =>
        {
            if (_pendingActionTurn == turn.Id) await proposals.RequireScreenAsync(turn, ct);
            return other is null ? Result.Success() : await other(turn, ct);
        };
    }

    private async Task<Result> SaveActionAsync(IAssistantTurn turn, AssistantActionToolData accepted, bool needsScreen,
        CancellationToken ct)
    {
        if (needsScreen && accepted.Resolution is { } resolution)
            accepted = accepted with { Resolution = resolution with { NeedsScreen = true } };
        var saved = await proposals.SaveAsync(turn, accepted, ct);
        if (saved.IsSuccess && !needsScreen) _pendingActionTurn = turn.Id;
        return saved;
    }

    private Func<IAssistantTurn, CancellationToken, Task<Result>>? SaveOther(AssistantToolExecution execution)
    {
        if (execution.Authoring is { } authoring)
            return (turn, ct) => proposals.SaveAuthoringAsync(turn, authoring.Id, authoring.Proposal, ct);
        if (execution.Report is { } report) return (turn, ct) => SaveReportAsync(turn, report, ct);
        return null;
    }

    private async Task<Result> SaveReportAsync(IAssistantTurn turn, AssistantReportDraft draft, CancellationToken ct)
    {
        if (user is not { UserId: { } owner, Access: { } access }) throw new InvalidOperationException("A session is required.");
        if (await reports.ExistsForMessageAsync(access, turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ReportOnePerTurn;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        reports.Add(access == Domain.Users.Access.Platform
            ? PlatformAssistantReport.Create(draft.Id, turn.ConversationId, turn.AssistantMessageId, owner, draft.Dataset, draft.Version,
                draft.Query, [.. draft.SubjectUserIds], nowUtc)
            : AssistantReport.Create(draft.Id, turn.ConversationId, turn.AssistantMessageId, owner, draft.Dataset, draft.Version,
                draft.Query, [.. draft.SubjectUserIds], nowUtc));
        return Result.Success();
    }
}
