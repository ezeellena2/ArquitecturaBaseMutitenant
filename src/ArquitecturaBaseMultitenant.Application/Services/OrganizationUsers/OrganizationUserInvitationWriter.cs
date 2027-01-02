using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Invita, reenvía y revoca dentro de la transacción del servicio; cada reenvío es una invitación independiente. Desde
/// una empresa, solo las invitaciones que se pueden resolver desde ella (<see cref="CompanyInvitationPolicy"/>): las
/// demás son ajenas (404).
/// </summary>
internal sealed class OrganizationUserInvitationWriter(
    IInvitationRepository invitations,
    IMemberRepository members,
    InvitationIssuer issuer,
    InvitationIssuingGuard destinations,
    ICurrentUser currentUser,
    OrganizationUserAccessRemover accessCleaner,
    OrganizationUserAssignmentWriter assignmentManager,
    IDurableIdempotencyWriter idempotency,
    TimeProvider timeProvider)
{
    internal async Task<Result<OrganizationInvitationIssuedResponse>> InviteAsync(InviteOrganizationUserRequest request,
        DesiredOrganizationUserAssignments desired, Guid? inviterId, Guid? credentialId, CancellationToken ct)
    {
        var email = EmailInput.Parse(request.Email, "email");
        if (email.IsFailure) return email.Error;
        var issue = new IssueInvitationRequest(email.Value, inviterId, InvitationChannel.Email)
        {
            InviterIntegrationCredentialId = credentialId,
        };
        var issued = await issuer.IssueWithMemberAsync(issue, ct, grant: Grant(desired));
        if (issued.IsFailure) return issued.Error;
        var assigned = await assignmentManager.SetAsync(issued.Value.MemberId, desired, ct,
            memberInUnitOfWork: issued.Value.Member);
        if (assigned.IsFailure) return assigned.Error;
        idempotency.BindReceipt(IntegrationWriteReceipts.Invitation, issued.Value.InvitationId);
        return new OrganizationInvitationIssuedResponse(issued.Value.InvitationId, issued.Value.ExpiresAtUtc);
    }

    /// <summary>
    /// Los locks de un número que se va a invitar desde «Cargar teléfonos», los mismos que toma el emisor antes de los topes.
    /// La carga los toma para todos sus números antes de reservar su lote en los topes del canal y de escribir (B9).
    /// </summary>
    internal Task LockPhoneAsync(PhoneNumber phone, CancellationToken ct) =>
        issuer.LockAsync(InvitationIdentity.ForPhone(phone), ct);

    /// <summary>
    /// Invita por teléfono desde «Cargar teléfonos» (decisión 11 de la E11), por el canal que nombra el módulo, con los locks
    /// de <see cref="LockPhoneAsync"/> ya tomados. Si el número ya tiene una invitación pendiente en la organización, la
    /// reemplaza, como Reenviar, con la empresa y los roles de ahora. Con <paramref name="reservedByCaller"/>, la carga reserva
    /// su lote entero en los topes del canal y esta invitación no vuelve a contar (B9).
    /// </summary>
    internal async Task<Result<Guid>> InviteByPhoneAsync(PhoneNumber phone, string channel,
        DesiredOrganizationUserAssignments desired, Guid inviterId, InvitationConsent consent, bool reservedByCaller,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var destination = InvitationIdentity.ForPhone(phone);
        var pending = await invitations.GetPendingByDestinationAsync(destination, ct);
        if (pending is not null)
        {
            await invitations.LockAsync(pending.Id, ct);
            var revoked = await accessCleaner.RevokeAsync([pending], timeProvider.GetUtcNow().UtcDateTime, ct);
            if (revoked.IsFailure) return revoked.Error;
        }
        var issued = await issuer.IssueWithMemberAsync(new IssueInvitationRequest(destination, inviterId, channel,
            pending?.MemberId, pending?.Id, consent, reservedByCaller), ct, grant: Grant(desired));
        if (issued.IsFailure) return issued.Error;
        var assigned = await assignmentManager.SetAsync(issued.Value.MemberId, desired, ct,
            memberInUnitOfWork: issued.Value.Member);
        return assigned.IsFailure ? assigned.Error : issued.Value.InvitationId;
    }

    // Lo que el correo muestra como Empresa y Roles, en el mismo orden que la vista previa.
    private static InvitationGrantRow Grant(DesiredOrganizationUserAssignments desired) => new([],
        [.. desired.CompanyRoles.Values.Select(selection => selection.Company.Name).Order(StringComparer.CurrentCulture)],
        [.. desired.OrganizationRoles.Select(role => role.Name).Order(StringComparer.Ordinal)
            .Concat(desired.CompanyRoles.Values.SelectMany(selection => selection.Roles).Select(role => role.Name)
                .Order(StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)]);

    internal async Task<Result<Guid>> ResendAsync(Guid invitationId, CompanyInvitationScope? company,
        CancellationToken ct)
    {
        var locked = await LockInvitationAsync(invitationId, company, ct);
        if (locked.IsFailure) return locked.Error;
        var invitation = locked.Value;
        if (invitation.Status != InvitationStatus.Pending) return InvitationErrors.Invalid;
        var revoked = await accessCleaner.RevokeAsync([invitation], timeProvider.GetUtcNow().UtcDateTime, ct);
        if (revoked.IsFailure) return revoked.Error;
        if (currentUser.UserId is not { } inviterId || inviterId == Guid.Empty) return AccessErrors.NotMember;
        // Reenviar no vuelve a preguntar: la invitación nueva conserva el consentimiento de la que reemplaza (179).
        var issued = await issuer.IssueAsync(new IssueInvitationRequest(invitation.Destination, inviterId,
            invitation.Channel, invitation.MemberId, invitation.Id, invitation.GetConsent()), ct);
        if (issued.IsSuccess) idempotency.BindReceipt(IntegrationWriteReceipts.Invitation, issued.Value);
        return issued;
    }

    internal async Task<Result> RevokeAsync(Guid invitationId, CompanyInvitationScope? company, CancellationToken ct)
    {
        var locked = await LockInvitationAsync(invitationId, company, ct);
        if (locked.IsFailure) return locked.Error;
        var revoked = await accessCleaner.RevokeAsync([locked.Value], timeProvider.GetUtcNow().UtcDateTime, ct);
        if (revoked.IsFailure) return revoked;
        return await accessCleaner.RemoveUnacceptedMemberIfOrphanedAsync(invitationId, locked.Value.MemberId, ct);
    }

    // Toma los locks del destino, de la invitación y de su persona, y recién ahí la lee: ve lo que confirmó quien los tenía, como quitar a
    // la persona, y reenviar no la vuelve a invitar. La que no existe, o es de otra organización, responde
    // NotFound (E9, CC1); desde una empresa, también la que no se puede resolver desde ella. Los del destino van en el
    // orden del emisor (identidad, cuentas dueñas, invitaciones), que reenviar vuelve a tomar: tomar la cuenta después de las
    // invitaciones del destino se cruzaría con la baja de esa cuenta (KAN-301). Solo los locks: a qué cuenta se ata lo decide
    // el emisor al reenviar, y revocar no depende de eso.
    private async Task<Result<Invitation>> LockInvitationAsync(Guid invitationId, CompanyInvitationScope? company,
        CancellationToken ct)
    {
        var missing = InvitationErrors.NotFound;
        if (await invitations.FindTargetAsync(invitationId, ct) is not { } target) return missing;
        await destinations.LockDestinationAsync(target.Destination, ct);
        await invitations.LockAsync(invitationId, ct);
        // Es el de quitar a la persona. Si la invitación venció sin registrarse, revocarla toma la fila antes que el bloqueo de sus datos,
        // y quitarla, al revés: sin esperarse acá se cruzarían (40P01).
        await members.LockAsync(target.MemberId, ct);
        var invitation = await invitations.GetByIdAsync(invitationId, ct);
        if (invitation is null) return missing;
        if (company is not null && !await CanResolveAsync(company, invitation.MemberId, ct)) return missing;
        return invitation;
    }

    // Lo que da la invitación son los roles y las membresías de su persona.
    private async Task<bool> CanResolveAsync(CompanyInvitationScope company, Guid memberId, CancellationToken ct)
    {
        var granted = await assignmentManager.GetSnapshotAsync(memberId, ct);
        return CompanyInvitationPolicy.CanResolve(company,
            granted.Assignments.Any(assignment => assignment.CompanyId is null),
            [.. granted.CompanyMemberships.Select(membership => (membership.CompanyId, membership.Status))]);
    }
}
