using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Corre como la cuenta del chat. Comprueba que ese chat la siga pudiendo representar y le pide al Asistente que guarde lo que confirmó.
/// El permiso que vale es el que tenía cuando se le mostró la propuesta: si lo cortó y volvió a darlo, aquel botón ya no sirve.
/// </summary>
internal sealed class WhatsAppLinkedActionRequester(IExecutionActorContext actors, WhatsAppAssistantAccessGuard access,
    IWhatsAppAssistantAccessReader reader, IEnumerable<IEmployeeAssistantConsent> consents, IEnumerable<ILinkedPersonActions> actions)
{
    internal const int ConfirmButton = 0;

    /// <summary>Con <paramref name="late"/> no guarda: solo dice si ya estaba hecho o si se puede ofrecer de nuevo.</summary>
    internal async Task<Result<WhatsAppPersonActionAnswer>> ConfirmAsync(WhatsAppPersonDetails details, bool late, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var grant = details.Grant;
        if (details.ProposalId is not { } proposalId || actors.Actor is not { Channel: CapabilityChannel.WhatsApp } actor
            || actor.OwnerUserId != grant.UserId || actor.TenantId != grant.TenantId) return AccessErrors.Wrong;
        if (await access.CheckAsync(grant.ChatId, grant.UserId, grant, ct) is not { } current) return await WhyNotAsync(grant, ct);
        // El número pasó a estar también en un celular: quien lo tenga pudo tocar el botón.
        if (current.Coexistence) return new WhatsAppPersonActionAnswer(WhatsAppPersonOutcome.OnScreen);
        if (details.Button != ConfirmButton) return new WhatsAppPersonActionAnswer(WhatsAppPersonOutcome.Change);
        if (actions.SingleOrDefault() is not { IsEnabled: true } assistant) return new WhatsAppPersonActionAnswer(WhatsAppPersonOutcome.Off);

        var done = late ? await assistant.ReviewAsync(proposalId, ct)
            : await assistant.ConfirmAsync(proposalId, async token => await access.CheckAsync(grant.ChatId, grant.UserId, grant, token) is { Coexistence: false }, ct);
        if (done.IsSuccess) return AnswerOf(done.Value);
        if (done.Error.Code == RequestErrors.InProgressCode) return done.Error;
        // La conversación se borró, o venció con su propuesta.
        return done.Error.Type == ErrorType.NotFound ? new WhatsAppPersonActionAnswer(WhatsAppPersonOutcome.Expired) : await WhyNotAsync(grant, ct);
    }

    /// <summary>
    /// Justo antes de mandar lo que se contesta a un botón. Con el número también en un celular, o con una persona que tomó el chat, solo va
    /// el enlace. Sin el permiso del chat no va nada.
    /// </summary>
    internal async Task<Result<WhatsAppPersonOutcome>> CheckDeliveryAsync(WhatsAppPersonDetails details, CancellationToken ct)
    {
        var grant = details.Grant;
        if (await access.CheckAsync(grant.ChatId, grant.UserId, grant, ct) is { } current)
            return current.Coexistence ? WhatsAppPersonOutcome.InApp : details.Outcome ?? WhatsAppPersonOutcome.InApp;
        return await IsTakenAsync(grant, ct) ? WhatsAppPersonOutcome.InApp : AccessErrors.Wrong;
    }

    private async Task<Result<WhatsAppPersonActionAnswer>> WhyNotAsync(WhatsAppAssistantGrant grant, CancellationToken ct) =>
        new WhatsAppPersonActionAnswer(consents.SingleOrDefault() is not { } consent || !await consent.IsEnabledAsync(ct) ? WhatsAppPersonOutcome.Off
            : await IsTakenAsync(grant, ct) ? WhatsAppPersonOutcome.Taken : WhatsAppPersonOutcome.NotAllowed);

    private async Task<bool> IsTakenAsync(WhatsAppAssistantGrant grant, CancellationToken ct) =>
        await reader.FindAsync(grant.ChatId, ct) is { TakenOrRequested: true, Grant: var current } && current == grant;

    private static WhatsAppPersonActionAnswer AnswerOf(LinkedPersonActionResult done) => new(done.Outcome switch
    {
        LinkedPersonActionOutcome.Saved => WhatsAppPersonOutcome.Saved,
        LinkedPersonActionOutcome.AlreadyDone => WhatsAppPersonOutcome.AlreadyDone,
        LinkedPersonActionOutcome.NeedsScreen => WhatsAppPersonOutcome.OnScreen,
        LinkedPersonActionOutcome.Ready => WhatsAppPersonOutcome.Late,
        LinkedPersonActionOutcome.Replaced => WhatsAppPersonOutcome.Replaced,
        LinkedPersonActionOutcome.Expired => WhatsAppPersonOutcome.Expired,
        LinkedPersonActionOutcome.Changed => WhatsAppPersonOutcome.ActionChanged,
        LinkedPersonActionOutcome.Forbidden => WhatsAppPersonOutcome.Forbidden,
        LinkedPersonActionOutcome.Off => WhatsAppPersonOutcome.Off,
        LinkedPersonActionOutcome.Rejected => WhatsAppPersonOutcome.Rejected,
        LinkedPersonActionOutcome.Unconfirmed => WhatsAppPersonOutcome.Unconfirmed,
        _ => throw new ArgumentOutOfRangeException(nameof(done)),
    }, done.Title, done.Message, done.Path);
}
