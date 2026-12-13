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
    /// <summary>Lo que hay que guardar de <paramref name="execution"/>, o null si no deja nada.</summary>
    internal Func<IAssistantTurn, CancellationToken, Task<Result>>? SaveOf(AssistantToolExecution execution)
    {
        ArgumentNullException.ThrowIfNull(execution);
        if (execution.Action is { Outcome: AssistantActionToolData.Accepted } accepted) return (turn, ct) => proposals.SaveAsync(turn, accepted, ct);
        if (execution.Authoring is { } authoring)
            return (turn, ct) => proposals.SaveAuthoringAsync(turn, authoring.Id, authoring.Proposal, ct);
        if (execution.Report is { } report) return (turn, ct) => SaveReportAsync(turn, report, ct);
        return null;
    }

    private async Task<Result> SaveReportAsync(IAssistantTurn turn, AssistantReportDraft draft, CancellationToken ct)
    {
        if (await reports.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ReportOnePerTurn;
        reports.Add(AssistantReport.Create(draft.Id, turn.ConversationId, turn.AssistantMessageId,
            user.UserId ?? throw new InvalidOperationException("A session is required."), draft.Dataset, draft.Version, draft.Query,
            [.. draft.SubjectUserIds], clock.GetUtcNow().UtcDateTime));
        return Result.Success();
    }
}
