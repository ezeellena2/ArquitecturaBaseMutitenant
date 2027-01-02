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
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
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
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Confirma desde un canal vinculado la propuesta que armó el Asistente. Mira primero el comprobante del intento, después el estado
/// de la propuesta y recién ahí guarda, por los identificadores sellados y con la clave que también usa la pantalla. Así dos toques,
/// un mensaje repetido o la aplicación a la vez dejan un solo efecto, y el que llega tarde se entera de que ya está hecho.
/// </summary>
internal sealed class LinkedPersonActionRequester(IExecutionActorContext actors, ICurrentUser user, AssistantAccessPolicy access,
    IAssistantProposalRepository proposals, IAssistantProposalService service, LinkedPersonActionResultBuilder results,
    IAssistantActionSaveInvoker invoker, IOptions<AssistantOptions> options, TimeProvider clock,
    ILogger<LinkedPersonActionRequester> logger) : ILinkedPersonActions
{
    public bool IsEnabled => options.Value.Channel.PersonActionsEnabled;

    public Task<Result<LinkedPersonActionResult>> ConfirmAsync(Guid proposalId, Func<CancellationToken, Task<bool>> channelAllowed, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(channelAllowed);
        return RunAsync(proposalId, channelAllowed, ct);
    }

    public Task<Result<LinkedPersonActionResult>> ReviewAsync(Guid proposalId, CancellationToken ct) => RunAsync(proposalId, null, ct);

    private Task<Result<LinkedPersonActionResult>> RunAsync(Guid proposalId, Func<CancellationToken, Task<bool>>? channelAllowed, CancellationToken ct) =>
        OperationLog.RunAsync<LinkedPersonActionResult>(logger, clock, channelAllowed is null ? "LinkedPersonActionReview" : "LinkedPersonActionConfirm", async () =>
        {
            if (actors.Actor is not { Channel: CapabilityChannel.WhatsApp, Access: Access.Business } actor
                || !await AuthorizedAsync(actor, ct)) return AccessErrors.Wrong;
            var done = await SettleAsync(actor, proposalId, await ConfirmAsync(actor, proposalId, channelAllowed, ct), late: channelAllowed is null, ct);
            if (await AuthorizedAsync(actor, ct)) return done;
            // Perder el acceso mientras se guardaba no deshace lo guardado. Ya no se cuenta qué fue, pero tampoco se puede decir que no se guardó.
            return done is { IsSuccess: true, Value.Outcome: LinkedPersonActionOutcome.Saved or LinkedPersonActionOutcome.AlreadyDone }
                ? new LinkedPersonActionResult(proposalId, done.Value.Action, LinkedPersonActionOutcome.Unconfirmed) : AccessErrors.Wrong;
        });

    private async Task<Result<LinkedPersonActionResult>> ConfirmAsync(ExecutionActor actor, Guid proposalId,
        Func<CancellationToken, Task<bool>>? channelAllowed, CancellationToken ct)
    {
        if (await proposals.FindAsync(actor.OwnerUserId, Access.Business, proposalId, ct) is not { Kind: AssistantProposal.ActionKind } proposal
            || results.DefinitionOf(proposal) is not { } action) return AssistantErrors.ProposalNotFound;
        if (proposal.State == AssistantProposalStatus.Applied) return results.Of(proposal, LinkedPersonActionOutcome.AlreadyDone);

        var confirmed = ConfirmedOf(proposal, action);
        if (await RecoverAsync(proposal, action, ct) is { } recovered) return recovered;

        var shown = await service.GetAsync(proposalId, ct);
        if (shown.IsFailure) return shown.Error;
        if (results.Closed(proposal, shown.Value) is { } closed) return closed;
        if (channelAllowed is null) return results.Of(proposal, LinkedPersonActionOutcome.Ready);
        var attempt = await service.AttemptAsync(proposalId, ct);
        if (attempt.IsFailure)
            return attempt.Error.Code == AssistantErrors.ProposalAlreadyAppliedCode
                ? results.Of(proposal, LinkedPersonActionOutcome.AlreadyDone) : await ExplainAsync(proposal, attempt.Error, ct);

        // Entre que se tocó el botón y ahora pudieron cortarlo o tomar el chat.
        if (!await channelAllowed(ct)) return AccessErrors.Wrong;
        var saved = await invoker.SaveAsync(confirmed, RequestOf(proposal, action, Guid.Parse(attempt.Value.IdempotencyKey)), ct);
        if (saved.IsFailure) return await ExplainAsync(proposal, saved.Error, ct);
        var outcome = await AcknowledgeAsync(proposal, saved.Value.AlreadySaved ? LinkedPersonActionOutcome.AlreadyDone : LinkedPersonActionOutcome.Saved, ct);
        return outcome.IsFailure ? outcome : outcome.Value with { Path = saved.Value.Path };
    }

    // El comprobante va antes que la versión: lo guardado pudo cambiar el destino o dejarlo sin efecto. Null si el intento no dejó uno.
    private async Task<Result<LinkedPersonActionResult>?> RecoverAsync(AssistantProposalBase proposal, AssistantActionDefinition action, CancellationToken ct)
    {
        if (proposal.ReadAttemptKeys() is not [.., { } previous]) return null;
        var recovered = await invoker.RecoverAsync(ConfirmedOf(proposal, action), RequestOf(proposal, action, previous.Key), ct);
        if (recovered.IsSuccess)
        {
            if (recovered.Value is null) return null;
            return await AcknowledgeAsync(proposal, LinkedPersonActionOutcome.AlreadyDone, ct);
        }
        // Sin acceso a la acción no hay comprobante que entregar, y el de la pantalla es de otra ruta: qué pasó lo dice la propuesta.
        if (recovered.Error.Code is CapabilityErrors.NotAvailableCode or RequestErrors.IdempotencyKeyReusedCode) return null;
        return recovered.Error;
    }

    /// <summary>
    /// Antes de decir que no se guardó nada, vuelve a mirar el intento: otra copia o la aplicación pudieron guardar mientras esta decidía, y
    /// lo que guardaron puede ser justo lo que la frenó, como un pedido parecido. Con un guardado en curso todavía no se sabe.
    /// </summary>
    private async Task<Result<LinkedPersonActionResult>> SettleAsync(ExecutionActor actor, Guid proposalId, Result<LinkedPersonActionResult> done, bool late,
        CancellationToken ct)
    {
        if (done.IsFailure || done.Value.Outcome is LinkedPersonActionOutcome.Saved or LinkedPersonActionOutcome.AlreadyDone or LinkedPersonActionOutcome.Unconfirmed
            || await proposals.FindAsync(actor.OwnerUserId, Access.Business, proposalId, ct) is not { } proposal
            || results.DefinitionOf(proposal) is not { } action) return done;
        if (proposal.State == AssistantProposalStatus.Applied) return results.Of(proposal, LinkedPersonActionOutcome.AlreadyDone);
        if (await RecoverAsync(proposal, action, ct) is { } recovered) return recovered;
        if (!await results.IsSavingAsync(proposal, ct)) return done;
        return late ? results.Of(proposal, LinkedPersonActionOutcome.Unconfirmed) : RequestErrors.InProgress;
    }

    // La aplicación pudo guardar en el medio con la misma clave, dejar otra versión o dejar sin efecto el destino. Eso se ve en la
    // propuesta, no en el rechazo: una clave usada por la pantalla que todavía no terminó es un guardado en curso.
    private async Task<Result<LinkedPersonActionResult>> ExplainAsync(AssistantProposalBase proposal, Error error, CancellationToken ct)
    {
        var now = await service.GetAsync(proposal.Id, ct);
        if (now.IsSuccess && results.Closed(proposal, now.Value) is { } closed) return closed;
        if (error.Code == RequestErrors.IdempotencyKeyReusedCode || error.Code == RequestErrors.InProgress.Code) return RequestErrors.InProgress;
        return error == AccessErrors.Wrong ? error : results.Rejected(proposal, error);
    }

    private async Task<Result<LinkedPersonActionResult>> AcknowledgeAsync(AssistantProposalBase proposal, LinkedPersonActionOutcome outcome,
        CancellationToken ct)
    {
        // El efecto ya quedó y tiene su comprobante: cortar acá solo dejaría la tarjeta sin marcar.
        ct.ThrowIfCancellationRequested();
        var marked = await service.AcknowledgeAsync(proposal.Id, ct);
        return marked.IsFailure ? marked.Error : results.Of(proposal, outcome);
    }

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
