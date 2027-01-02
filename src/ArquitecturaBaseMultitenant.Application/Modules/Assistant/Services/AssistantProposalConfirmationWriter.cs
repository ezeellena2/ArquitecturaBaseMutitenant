using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Reserva los intentos y comprueba los guardados de la pantalla antes de marcar aplicada la propuesta.</summary>
internal sealed class AssistantProposalConfirmationWriter(IAssistantProposalRepository proposals, AssistantProposalBuilder builder,
    ICurrentUser user, IAssistantTurnRepository turns, TimeProvider clock, IEnumerable<IAssistantActionWriteGuard> writeGuards)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// La clave del intento de guardar: la misma mientras ese intento no termine; una nueva después de un 4xx. Si una clave ya
    /// terminó en 2xx, la marca aplicada y responde <c>AlreadyApplied</c> (la transacción se confirma igual).
    /// </summary>
    internal async Task<Result<AssistantProposalAttemptResponse>> AttemptAsync(Guid id, AssistantActionDefinition? action, CancellationToken ct)
    {
        if (user.UserId is not { } owner || user.Access is not { } access) return AssistantErrors.ProposalNotFound;
        var proposal = await proposals.LockAsync(owner, access, id, ct);
        if (proposal is null) return AssistantErrors.ProposalNotFound;
        if (Closed(proposal) is { } closed) return closed;
        var attempts = await builder.ReadAttemptsAsync(proposal, action, ct);
        if (attempts.Saved is { } saved)
        {
            proposal.MarkApplied(saved.ResponseLocation, Now);
            return AssistantErrors.ProposalAlreadyApplied(saved.ResponseLocation);
        }
        if (attempts.Unconfirmed) return AssistantErrors.ProposalUnavailable("unconfirmed", null);
        if (proposal.SealedJson is { } json)
        {
            var seal = AssistantTurnJson.Restore<AssistantProposalSeal>(json);
            var turn = await turns.GetAsync(owner, access, seal.TurnId, false, ct);
            if (turn is not { Status: AssistantTurnStatus.Complete } || turn.ConversationId != proposal.ConversationId
                || turn.AssistantMessageId != proposal.MessageId || (await builder.BuildAsync(proposal, ct)).Response.State != AssistantProposalState.New)
                return AssistantErrors.ProposalUnavailable("unavailable", "version");
        }
        // En curso o sin usar todavía: dos pestañas usan la misma. Terminada sin guardar, va otra.
        if (attempts.Latest is { } latest && attempts.LatestState?.ResponseStatusCode is null)
            return new AssistantProposalAttemptResponse(latest.Key.ToString("D"));
        var key = Guid.NewGuid();
        proposal.AddAttemptKey(key, Now);
        return new AssistantProposalAttemptResponse(key.ToString("D"));
    }

    /// <summary>
    /// La pantalla guardó: al crear, una clave terminó en 2xx en su ruta; al quitar o dar de baja, el destino ya no se resuelve;
    /// al editar, la versión de ahora es la del cuerpo y distinta de la de la propuesta. Sin poder comprobarlo, <c>NotApplied</c>.
    /// </summary>
    internal async Task<Result> ApplyAsync(Guid id, AssistantProposalAppliedRequest request, AssistantProposalView view, CancellationToken ct)
    {
        if (user.UserId is not { } owner || user.Access is not { } access) return AssistantErrors.ProposalNotFound;
        var proposal = await proposals.LockAsync(owner, access, id, ct);
        if (proposal is null) return AssistantErrors.ProposalNotFound;
        if (proposal.State == AssistantProposalStatus.Applied) return Result.Success();
        if (Closed(proposal) is { } closed) return closed;
        switch (view.Action?.Kind)
        {
            case AssistantActionKind.Create:
                if ((await builder.ReadAttemptsAsync(proposal, view.Action, ct)).Saved is not { } saved) return AssistantErrors.ProposalNotApplied;
                proposal.MarkApplied(saved.ResponseLocation, Now);
                return Result.Success();
            case AssistantActionKind.Remove:
                if (view.Response.UnavailableReason != AssistantProposalUnavailableReason.Target) return AssistantErrors.ProposalNotApplied;
                proposal.MarkApplied(null, Now);
                return Result.Success();
            // Dar de baja (otra, sin cuerpo con versión): la fuente deja de resolver el destino cuando ya no se le aplica.
            case AssistantActionKind.Other when view.Response.UnavailableReason == AssistantProposalUnavailableReason.Target:
                proposal.MarkApplied(null, Now);
                return Result.Success();
            case AssistantActionKind.Edit or AssistantActionKind.Other:
                if (request.Version is not { } version || view.Review?.Target?.Version != version || version == proposal.BaseVersion)
                    return AssistantErrors.ProposalNotApplied;
                if (!await CheckWriteAsync(proposal, view.Review, version, ct))
                    return AssistantErrors.ProposalNotApplied;
                proposal.MarkApplied(null, Now);
                return Result.Success();
            default:
                return AssistantErrors.ProposalUnavailable("unavailable", "version");
        }
    }

    /// <summary>
    /// El guardado del servidor ya dejó su comprobante: la propuesta queda aplicada. Si otra la reemplazó en el medio, el efecto
    /// igual quedó y la tarjeta conserva su estado.
    /// </summary>
    internal async Task<Result> AcknowledgeAsync(Guid id, CancellationToken ct)
    {
        if (user.UserId is not { } owner || user.Access is not { } access) return AssistantErrors.ProposalNotFound;
        if (await proposals.LockAsync(owner, access, id, ct) is not { } proposal) return AssistantErrors.ProposalNotFound;
        if (proposal.State == AssistantProposalStatus.New) proposal.MarkApplied(null, Now);
        return Result.Success();
    }

    // La revisión previa a la transacción solo identifica qué bloquear. Bajo esos bloqueos se vuelve a autorizar y a
    // contrastar el sello antes de marcar, también si la UoW reintenta la operación.
    private async Task<bool> CheckWriteAsync(AssistantProposalBase proposal, AssistantActionReview review, uint version, CancellationToken ct)
    {
        var guards = writeGuards.Where(guard => guard.ActionKey == proposal.ActionKey).ToArray();
        if (!review.RequiresWriteGuard) return guards.Length == 0;
        if (version == 0 || proposal.TargetId is not { } targetId || review.Target?.Id != targetId) return false;
        if (guards.Length != 1 || !await guards[0].CheckAsync(targetId, proposal.BaseVersion, version, proposal.OwnerUserId,
                proposal.CreatedAtUtc, review.References, ct)) return false;

        var current = await builder.BuildAsync(proposal, ct, version);
        return current.Response.State == AssistantProposalState.New && current.Action?.Key == proposal.ActionKey
            && current.Review is { RequiresWriteGuard: true, Target: { } target } verified && target.Id == targetId && target.Version == version
            && review.References.Count == verified.References.Count && review.References.ToHashSet().SetEquals(verified.References);
    }

    private static Error? Closed(AssistantProposalBase proposal) => proposal.State switch
    {
        AssistantProposalStatus.Applied => AssistantErrors.ProposalAlreadyApplied(proposal.AppliedLocation),
        AssistantProposalStatus.Replaced => AssistantErrors.ProposalUnavailable("replaced", null),
        _ => null,
    };
}
