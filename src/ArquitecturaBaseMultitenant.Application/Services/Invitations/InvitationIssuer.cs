using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Configuration.Invitations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Emite dentro de la transacción del llamador y encola el mensaje en su outbox; no tiene ruta propia. Cada invitación pasa
/// antes por los topes de su canal (<see cref="IInvitationAdmission"/>): por correo, el de quien invita, el de la
/// organización y el global (ADR 0063); por WhatsApp, los de «Cargar teléfonos», también al reenviar desde Usuarios o desde
/// una empresa (B9). Pasado un tope, no se guarda ni se manda nada.
/// </summary>
internal sealed class InvitationIssuer(IInvitationRepository invitations, IMemberRepository members,
    ITenantContext tenantContext, IInvitationTokenProtector tokens, InvitationIssuingGuard guard,
    InvitationDeliveryIssuer delivery, IEnumerable<IInvitationAdmission> admissions, IMessageQueue queue,
    IOptions<InvitationOptions> options, TimeProvider timeProvider)
{
    public async Task<Result<Guid>> IssueAsync(IssueInvitationRequest request, CancellationToken cancellationToken)
    {
        var issued = await IssueWithMemberAsync(request, cancellationToken);
        return issued.IsFailure ? issued.Error : issued.Value.InvitationId;
    }

    /// <summary>
    /// Los locks que una invitación toma antes de los topes de su canal: el destino y la cuenta que ya lo tiene, si hay una.
    /// Una carga que reserva su lote entero los toma para todos sus destinos antes de reservar, así los topes van después de
    /// los mismos locks que en una invitación suelta y no escribe nada si el lote no entra (B9).
    /// </summary>
    internal async Task LockAsync(InvitationIdentity destination, CancellationToken cancellationToken)
    {
        var owners = await guard.LockAsync(destination, cancellationToken);
        if (owners.Count == 1) await members.LockUserAsync(owners[0], cancellationToken);
    }

    public async Task<Result<IssuedInvitation>> IssueWithMemberAsync(IssueInvitationRequest request,
        CancellationToken cancellationToken, TenantSettings? preparedSettings = null, InvitationGrantRow? grant = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Destination);
        if ((request.InviterUserId ?? request.InviterIntegrationCredentialId) is not { } actorId || actorId == Guid.Empty)
            throw new ArgumentException("An inviter is required.", nameof(request));
        if (request.MemberId == Guid.Empty) throw new ArgumentException("The member id cannot be empty.", nameof(request));
        var tenantId = tenantContext.RequiredTenantId;
        if (!await delivery.IsAvailableAsync(request.Channel, cancellationToken)) return InvitationErrors.ChannelUnavailable;
        var checkedRequest = await guard.CheckAsync(tenantId, request, cancellationToken);
        if (checkedRequest.IsFailure) return checkedRequest.Error;
        var pendingInvitation = await invitations.GetPendingByDestinationAsync(request.Destination, cancellationToken);
        if (pendingInvitation is not null && pendingInvitation.Id != request.ReplacingInvitationId)
            return InvitationErrors.AlreadyPending;
        var (organization, userId) = checkedRequest.Value;
        var destination = await delivery.ResolveAsync(request.Channel, request.Destination, userId, cancellationToken);
        if (destination.IsFailure) return destination.Error;
        if (userId is { } knownUserId) await members.LockUserAsync(knownUserId, cancellationToken);
        var member = request.MemberId is { } requestedMemberId
            ? await members.GetByIdAsync(requestedMemberId, cancellationToken)
            : userId is { } recipientId
                ? await members.GetByUserIdAsync(recipientId, cancellationToken) : null;
        if (request.MemberId is not null && member is null) return MemberErrors.NotFound;
        if (member?.UserId is { } boundUserId && userId != boundUserId) return InvitationErrors.WrongAccount;
        // Los topes del canal van después de los demás locks; una carga que reserva su lote entero no cuenta de nuevo.
        if (!request.ReservedByCaller)
            foreach (var admission in admissions.Where(value => value.Channel == request.Channel))
            {
                var allowed = await admission.ReserveAsync(actorId, tenantId, cancellationToken);
                if (allowed.IsFailure) return allowed.Error;
            }
        if (member is null)
        {
            member = userId is { } existingId ? Member.Invite(existingId) : Member.Invite();
            members.Add(member);
        }
        else if (member.PrepareForInvitation().IsFailure)
        {
            return MemberErrors.InvalidTransition;
        }
        var secret = tokens.GenerateSecret();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var invitation = Invitation.Issue(member.Id, request.InviterUserId, request.Destination, request.Channel,
            tokens.Hash(secret), nowUtc, TimeSpan.FromDays(options.Value.LifetimeDays),
            request.Consent, request.InviterIntegrationCredentialId);
        invitations.Add(invitation);
        // Vence por fecha, sin que nadie haga nada: si llega a esa hora sin aceptarse, este aviso la deja en la auditoría.
        var expiry = CheckInvitationExpiries.For(tenantId, invitation.ExpiresAtUtc);
        await queue.SendAtAsync(expiry, expiry.DueUtc, nowUtc, cancellationToken);
        var token = tokens.Protect(new InvitationTokenData(tenantId, invitation.Id, secret));
        // B6: la invitación guarda el mensaje de la cola que la lleva; su estado de entrega sale de ahí al leer.
        if (await delivery.EnqueueAsync(invitation, organization, token, userId, destination.Value, cancellationToken,
                preparedSettings, grant) is { } outboxMessageId)
            invitation.AttachOutboxMessage(outboxMessageId);
        return new IssuedInvitation(invitation.Id, member, invitation.ExpiresAtUtc);
    }
}
