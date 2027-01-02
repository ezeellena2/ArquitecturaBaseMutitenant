using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Confirma desde un canal vinculado la propuesta que armó el Asistente. Mira primero el comprobante del intento, después el estado
/// de la propuesta y recién ahí guarda, por los identificadores sellados y con la clave que también usa la pantalla. Así dos toques,
/// un mensaje repetido o la aplicación a la vez dejan un solo efecto, y el que llega tarde se entera de que ya está hecho.
/// </summary>
internal sealed class LinkedPersonActionRequester(IExecutionActorContext actors, ICurrentUser user, AssistantAccessPolicy access,
    IAssistantProposalRepository proposals, IAssistantProposalService service, AssistantActionCatalog catalog,
    IAssistantActionSaveInvoker invoker, TimeProvider clock,
    ILogger<LinkedPersonActionRequester> logger) : ILinkedPersonActions
{
    public Task<Result<LinkedPersonActionResult>> ConfirmAsync(Guid proposalId, CancellationToken ct) =>
        OperationLog.RunAsync<LinkedPersonActionResult>(logger, clock, "LinkedPersonActionConfirm", async () =>
        {
            if (actors.Actor is not { Channel: CapabilityChannel.WhatsApp, Access: Access.Business } actor
                || !await AuthorizedAsync(actor, ct)) return AccessErrors.Wrong;
            var done = await ConfirmAsync(actor, proposalId, ct);
            // Perder el acceso mientras se guardaba no deshace lo guardado, pero ya no se le cuenta a nadie.
            return await AuthorizedAsync(actor, ct) ? done : AccessErrors.Wrong;
        });

    private async Task<Result<LinkedPersonActionResult>> ConfirmAsync(ExecutionActor actor, Guid proposalId, CancellationToken ct)
    {
        if (await proposals.FindAsync(actor.OwnerUserId, Access.Business, proposalId, ct) is not { Kind: AssistantProposal.ActionKind } proposal
            || catalog.DefinitionOf(proposal.ActionKey) is not { } action) return AssistantErrors.ProposalNotFound;
        if (proposal.State == AssistantProposalStatus.Applied) return Outcome(proposal, LinkedPersonActionOutcome.AlreadyDone);

        var confirmed = ConfirmedOf(proposal, action);
        if (proposal.ReadAttemptKeys() is [.., { } previous])
        {
            // El comprobante va antes que la versión: lo guardado pudo cambiar el destino o dejarlo sin efecto.
            var recovered = await invoker.RecoverAsync(confirmed, RequestOf(proposal, action, previous.Key), ct);
            // Sin acceso a la acción no hay comprobante que entregar. El motivo (el permiso, el módulo) lo dice la propuesta, abajo.
            if (recovered.IsFailure && recovered.Error.Code != CapabilityErrors.NotAvailableCode) return recovered.Error;
            if (recovered.IsSuccess && recovered.Value is not null) return await AcknowledgeAsync(proposal, LinkedPersonActionOutcome.AlreadyDone, ct);
        }

        var shown = await service.GetAsync(proposalId, ct);
        if (shown.IsFailure) return shown.Error;
        if (shown.Value is { State: AssistantProposalState.New, ConfirmIn: not "chat" })
            return Outcome(proposal, LinkedPersonActionOutcome.NeedsScreen);
        var attempt = await service.AttemptAsync(proposalId, ct);
        if (attempt.IsFailure)
            return attempt.Error.Code == AssistantErrors.ProposalAlreadyAppliedCode
                ? Outcome(proposal, LinkedPersonActionOutcome.AlreadyDone) : await ExplainAsync(proposal, attempt.Error, ct);

        var saved = await invoker.SaveAsync(confirmed, RequestOf(proposal, action, Guid.Parse(attempt.Value.IdempotencyKey)), ct);
        return saved.IsSuccess
            ? await AcknowledgeAsync(proposal, saved.Value.AlreadySaved ? LinkedPersonActionOutcome.AlreadyDone : LinkedPersonActionOutcome.Saved, ct)
            : await ExplainAsync(proposal, saved.Error, ct);
    }

    // La aplicación pudo guardar en el medio con la misma clave, dejar otra versión o dejar sin efecto el destino. Eso se ve en la
    // propuesta, no en el rechazo: una clave usada por la pantalla que todavía no terminó es un guardado en curso.
    private async Task<Result<LinkedPersonActionResult>> ExplainAsync(AssistantProposalBase proposal, Error error, CancellationToken ct)
    {
        var now = await service.GetAsync(proposal.Id, ct);
        if (now.IsSuccess && now.Value.State == AssistantProposalState.Applied) return Outcome(proposal, LinkedPersonActionOutcome.AlreadyDone);
        return error.Code == RequestErrors.IdempotencyKeyReusedCode ? RequestErrors.InProgress : error;
    }

    private async Task<Result<LinkedPersonActionResult>> AcknowledgeAsync(AssistantProposalBase proposal, LinkedPersonActionOutcome outcome,
        CancellationToken ct)
    {
        // El efecto ya quedó y tiene su comprobante: cortar acá solo dejaría la tarjeta sin marcar.
        ct.ThrowIfCancellationRequested();
        var marked = await service.AcknowledgeAsync(proposal.Id, ct);
        return marked.IsFailure ? marked.Error : Outcome(proposal, outcome);
    }

    private static LinkedPersonActionResult Outcome(AssistantProposalBase proposal, LinkedPersonActionOutcome outcome) =>
        new(proposal.Id, proposal.ActionKey, outcome);

    private static AssistantActionResolution ConfirmedOf(AssistantProposalBase proposal, AssistantActionDefinition action)
    {
        var seal = proposal.SealedJson is { } json ? AssistantTurnJson.Restore<AssistantProposalSeal>(json) : null;
        var confirmed = new AssistantActionResolution(action, proposal.TargetId, proposal.BaseVersion,
            AssistantTurnJson.Restore<AssistantProposalValues>(proposal.Values).Values)
        {
            // Sin sello no se sabe qué se mostró: se revisa en la pantalla.
            NeedsScreen = seal?.NeedsScreen ?? true,
            References = seal?.References ?? [],
        };
        return action.Requirement.CompanyField is { } field
            ? confirmed with { CompanyId = AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(confirmed, field)) } : confirmed;
    }

    // Lo que se confirma no cambia después de proponerlo: la huella es la misma en cada intento de esta propuesta.
    private static IdempotentRequest RequestOf(AssistantProposalBase proposal, AssistantActionDefinition action, Guid key)
    {
        var body = $"{proposal.Id:D}|{proposal.ActionKey}|{proposal.TargetId:D}|{proposal.BaseVersion}|{proposal.Values}";
        return new(key, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))), AssistantActionSaved.RouteOf(action));
    }

    private async Task<bool> AuthorizedAsync(ExecutionActor actor, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!SameActor(actor)) return false;
        var allowed = await access.CanExecuteAsync(Access.Business, [], null, ct);
        ct.ThrowIfCancellationRequested();
        return allowed && SameActor(actor);
    }

    private bool SameActor(ExecutionActor actor) => actors.Actor == actor && user.Access == Access.Business
        && user.IntegrationCredentialId is null && actor.OwnerUserId != Guid.Empty && user.UserId == actor.OwnerUserId;
}
