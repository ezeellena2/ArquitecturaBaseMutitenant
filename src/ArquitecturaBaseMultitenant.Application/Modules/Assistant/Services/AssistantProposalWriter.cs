using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Escribe la propuesta adentro de la transacción del llamador (ADR 0068 §8 y §10): la guarda con el mensaje del turno y
/// reemplaza la nueva anterior de su clase; da la clave de cada intento de guardar y la marca aplicada cuando el servidor lo
/// comprueba.
/// </summary>
internal sealed class AssistantProposalWriter(IAssistantProposalRepository proposals, AssistantProposalBuilder builder, ICurrentUser user,
    IStructuredAuthoring authoring, IAssistantAttachmentRepository attachments, TimeProvider clock, AssistantAccessPolicy access,
    IAssistantTurnRepository turns, AssistantHomeAuthoringPolicy homeAuthoring)
{
    private Guid Owner => user.UserId ?? throw new InvalidOperationException("A session is required.");
    private Domain.Users.Access Access => user.Access ?? throw new InvalidOperationException("An access is required.");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>La propuesta aceptada del turno, con su mensaje: una por turno, y la nueva anterior de su clase queda reemplazada.</summary>
    internal async Task<Result> SaveAsync(IAssistantTurn turn, AssistantActionToolData accepted, CancellationToken ct)
    {
        if (accepted is not { Outcome: AssistantActionToolData.Accepted, ProposalId: { } id, Resolution: { } resolution })
            throw new InvalidOperationException("Only an accepted proposal is saved.");
        if (await proposals.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ActionOnePerTurn;
        // La nueva anterior se toma con lock y se lee después: un intento de guardarla que la tiene la deja con su clave.
        foreach (var previous in await proposals.LockNewAsync(turn.ConversationId, [AssistantProposal.ActionKind], ct)) previous.Replace();
        var values = AssistantTurnJson.Serialize(new AssistantProposalValues(accepted.WrittenTarget, resolution.Values));
        proposals.Add(AssistantProposal.Create(id, turn.ConversationId, turn.AssistantMessageId, Owner, resolution.Action.Id,
            resolution.Action.Version, values, resolution.TargetId, resolution.BaseVersion, Now));
        return Result.Success();
    }

    internal async Task<Result> SaveAuthoringAsync(IAssistantTurn turn, Guid id, StructuredAuthoringDraft accepted, CancellationToken ct)
    {
        if (Access != Domain.Users.Access.Business) return AssistantErrors.ProposalNotFound;
        if (accepted.ExampleAttachmentId is { } exampleId)
        {
            var example = await attachments.GetAsync(Owner, Access, turn.ConversationId, exampleId, ct);
            if (accepted.Kind != StructuredAuthoringKind.Form || accepted.ExamplePreview is null
                || example is not { MessageId: { } bound } || bound != turn.UserMessageId
                || !StructuredAuthoringExampleMedia.Supports(example.MediaType))
                return AssistantErrors.AttachmentNotFound;
        }
        if (accepted.Kind == StructuredAuthoringKind.CatalogImport
            && (accepted.CatalogId is null || accepted.SpreadsheetAttachmentId is null)) return AssistantErrors.ProposalNotFound;
        if (accepted.SpreadsheetAttachmentId is { } attachmentId)
        {
            var row = await attachments.GetAsync(Owner, Access, turn.ConversationId, attachmentId, ct);
            if (row is not { MessageId: { } messageId }
                || AssistantAuthoringSpreadsheetPolicy.SafeFileName(row.MediaType) is null) return AssistantErrors.AttachmentNotFound;
            if (messageId != turn.UserMessageId)
            {
                if (await turns.GetWorkAsync(turn.Id, false, ct) is not { } work) return AssistantErrors.AttachmentNotFound;
                var prior = await homeAuthoring.ReadSpreadsheetSourceAsync(turn, work, ct);
                if (prior.IsFailure) return prior.Error;
                if (prior.Value != new AssistantContinuedSpreadsheet(attachmentId, messageId)) return AssistantErrors.AttachmentNotFound;
            }
            accepted = accepted with
            {
                Content = AssistantAuthoringSpreadsheetPolicy.MarkImportSource(accepted.Content),
                SpreadsheetMessageId = messageId == turn.UserMessageId ? null : messageId,
            };
        }
        if (await proposals.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ActionOnePerTurn;
        var kind = accepted.Kind switch
        {
            StructuredAuthoringKind.Form => AssistantProposal.FormKind,
            StructuredAuthoringKind.Catalog => AssistantProposal.CatalogKind,
            StructuredAuthoringKind.CatalogImport => AssistantProposal.CatalogImportKind,
            _ => throw new ArgumentOutOfRangeException(nameof(accepted)),
        };
        var correction = accepted.Kind == StructuredAuthoringKind.Form && await turns.GetWorkAsync(turn.Id, false, ct) is
            { AuthoringHandoffKind: AssistantHomeAuthoringKind.Continue, AuthoringHandoffProposalId: { } corrected } ? corrected : (Guid?)null;
        var previous = await proposals.LockNewAsync(turn.ConversationId, AssistantProposal.ReplacementKinds(kind), ct);
        // El recibo de Forms ya aplicado no se reemplaza. Los locks de las propuestas y el recibo se consultan en la misma unidad.
        var outcomes = await authoring.GetOutcomesAsync([.. previous.Select(row => row.Id)], ct);
        if (outcomes.IsFailure) return outcomes.Error;
        string[] required = accepted.Kind switch
        {
            StructuredAuthoringKind.Form => [Permissions.Forms.Manage],
            StructuredAuthoringKind.Catalog => [Permissions.Forms.CatalogsManage],
            StructuredAuthoringKind.CatalogImport => [Permissions.Forms.CatalogsManage, Permissions.Forms.CatalogsRead],
            _ => throw new InvalidOperationException("Unknown authoring proposal."),
        };
        var appliedIds = outcomes.Value.Select(row => row.ProposalId).ToHashSet();
        if (correction is { } origin)
        {
            var original = previous.SingleOrDefault(row => row.Id == origin && row.Kind == AssistantProposal.FormKind
                && row.OwnerUserId == Owner && turn.ContextMessageIds.Contains(row.MessageId));
            if (original?.Content is not { } raw || appliedIds.Contains(origin)) return AssistantErrors.ProposalNotFound;
            var ids = authoring.ChangedFormQuestionIds(AssistantTurnJson.Restore<StructuredAuthoringDraft>(raw), accepted);
            accepted = accepted with { ChangedQuestionIds = ids.Count == 0 ? null : ids };
        }
        if (!await access.CanExecuteAsync(Access, required, null, ct, "forms")) return AccessErrors.Wrong;
        foreach (var row in previous)
            if (!appliedIds.Contains(row.Id)) row.Replace();
        proposals.Add(AssistantProposal.CreateAuthoring(id, turn.ConversationId, turn.AssistantMessageId, Owner,
            kind, AssistantTurnJson.Serialize(accepted), Now));
        return Result.Success();
    }

    /// <summary>
    /// La clave del intento de guardar: la misma mientras ese intento no termine; una nueva después de un 4xx. Si una clave ya
    /// terminó en 2xx, la marca aplicada y responde <c>AlreadyApplied</c> (la transacción se confirma igual).
    /// </summary>
    internal async Task<Result<AssistantProposalAttemptResponse>> AttemptAsync(Guid id, AssistantActionDefinition? action, CancellationToken ct)
    {
        var proposal = await proposals.LockAsync(Owner, Access, id, ct);
        if (proposal is null) return AssistantErrors.ProposalNotFound;
        if (Closed(proposal) is { } closed) return closed;
        var attempts = await builder.ReadAttemptsAsync(proposal, action, ct);
        if (attempts.Saved is { } saved)
        {
            proposal.MarkApplied(saved.ResponseLocation, Now);
            return AssistantErrors.ProposalAlreadyApplied(saved.ResponseLocation);
        }
        if (attempts.Unconfirmed) return AssistantErrors.ProposalUnavailable("unconfirmed", null);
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
        var proposal = await proposals.LockAsync(Owner, Access, id, ct);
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
                proposal.MarkApplied(null, Now);
                return Result.Success();
            default:
                return AssistantErrors.ProposalUnavailable("unavailable", "version");
        }
    }

    private static Error? Closed(AssistantProposal proposal) => proposal.State switch
    {
        AssistantProposalStatus.Applied => AssistantErrors.ProposalAlreadyApplied(proposal.AppliedLocation),
        AssistantProposalStatus.Replaced => AssistantErrors.ProposalUnavailable("replaced", null),
        _ => null,
    };
}
