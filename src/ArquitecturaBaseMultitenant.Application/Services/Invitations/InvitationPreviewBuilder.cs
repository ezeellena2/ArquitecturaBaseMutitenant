using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>Lee exclusivamente dentro del alcance probado y no consume ni modifica la invitación.</summary>
internal sealed class InvitationPreviewBuilder(IInvitationReader invitations, IUserLookup lookup,
    ILoginMethodReader methods, LoginMethodAvailabilityPolicy availability, IInvitationFlowContext flow,
    TimeProvider timeProvider, IInvitationTokenProtector tokens, IEnumerable<ILoginCodeChannel> codeChannels,
    IUserStatusReader accounts)
{
    internal async Task<InvitationPreviewResponse> BuildAsync(InvitationTokenData proof, string tokenHash, CancellationToken ct)
    {
        var row = await invitations.FindByIdAsync(proof.InvitationId, ct);
        if (row is null || row.Id != proof.InvitationId || row.TenantId != proof.TenantId
            || row.TenantKind != TenantKind.Business || !HashEquals(row.TokenHash, tokenHash)
            || row.Status == InvitationStatus.Revoked || row.MemberStatus == MemberStatus.Removed)
            return new(InvitationPreviewState.Invalid);
        var userId = await flow.GetUserIdAsync(ct);
        if (row.Status == InvitationStatus.Accepted)
        {
            if (userId is null && row.AcceptedByUserId is { } newlyCreated && row.MemberStatus == MemberStatus.Active
                && row.TenantStatus == TenantStatus.Active && flow.ReadContinuation() is { } original
                && Invitation.CanBootstrap(row.Status, row.AcceptedAtUtc, row.BootstrapNonceHash,
                    tokens.Hash(original.Nonce), timeProvider.GetUtcNow().UtcDateTime)
                && await flow.RestoreSessionAsync(newlyCreated, ct)) userId = newlyCreated;
            if (row.AcceptedByUserId is not { } accepted || userId != accepted || row.MemberStatus != MemberStatus.Active
                || row.TenantStatus != TenantStatus.Active) return new(InvitationPreviewState.Invalid);
            var methodsForAccepted = await methods.ListByUserIdAsync(accepted, ct);
            var hasPersonalBackup = await availability.HasPersonalBackupAsync(accepted, methodsForAccepted, ct);
            return await PresentAsync(row, InvitationPreviewState.Accepted, ct) with { NeedsPersonalLoginMethod = !hasPersonalBackup };
        }
        if (timeProvider.GetUtcNow().UtcDateTime >= row.ExpiresAtUtc) return await PresentAsync(row, InvitationPreviewState.Expired, ct);
        if (row.TenantStatus == TenantStatus.Suspended) return await PresentAsync(row, InvitationPreviewState.OrganizationSuspended, ct);
        if (row.TenantStatus != TenantStatus.Active || row.MemberStatus != MemberStatus.Invited)
            return new(InvitationPreviewState.Invalid);
        var owners = await lookup.FindAcceptingOwnersAsync(accounts, row.Destination, ct);
        if (owners.Count > 1 || row.MemberUserId is { } bound && (owners.Count != 1 || owners[0] != bound))
            return new(InvitationPreviewState.Invalid);
        var owner = owners.Count == 0 ? (Guid?)null : owners[0];
        var state = userId is not null && userId != owner ? InvitationPreviewState.WrongSession
            : owner is null ? InvitationPreviewState.NoAccount
            : userId is null ? InvitationPreviewState.SignInRequired : InvitationPreviewState.Ready;
        var emailCode = false;
        var google = false;
        // Una invitación por teléfono se acepta con el código por WhatsApp; sin canal (o sin medio de pago) no se puede.
        var phoneCode = row.Destination.IsPhone && codeChannels.Any(channel => channel.SupportedMethodType == LoginMethodType.Phone && channel.IsAvailable);
        if (owner is { } existing)
        {
            var ownerPhone = false;
            foreach (var method in await methods.ListByUserIdAsync(existing, ct))
            {
                if (!await availability.IsAvailableAsync(existing, method, ct)) continue;
                emailCode |= method.Type == LoginMethodType.Email && method.Value == row.Destination.Value;
                google |= method.Type == LoginMethodType.Google && method.ContactEmail is { } contact && row.Destination.Email == contact;
                ownerPhone |= method.Type == LoginMethodType.Phone && method.Value == row.Destination.Value;
            }
            phoneCode &= ownerPhone;
        }
        Email? currentEmail = null;
        string? currentName = null;
        if (state == InvitationPreviewState.WrongSession && userId is { } current)
        {
            // Tablero Invitacion (sesión ajena): «Seguir como Lucía».
            currentName = await lookup.FindDisplayNameAsync(current, ct);
            var ownMethods = await methods.ListByUserIdAsync(current, ct);
            var primary = ownMethods.FirstOrDefault(method => method.IsPrimary && method.VerifiedAtUtc is not null);
            currentEmail = primary?.Type == LoginMethodType.Email
                ? Email.Create(primary.Value).Value : primary?.ContactEmail;
        }
        return await PresentAsync(row, state, ct) with
        {
            CanUseEmailCode = emailCode,
            CanUseGoogle = google,
            CurrentAccountEmail = currentEmail,
            CurrentAccountName = currentName,
            CanUsePhoneCode = phoneCode
        };
    }

    private async Task<InvitationPreviewResponse> PresentAsync(InvitationRow row, InvitationPreviewState state,
        CancellationToken ct)
    {
        var grant = await invitations.FindGrantAsync(row.MemberId, row.InviterUserId, ct);
        return new(state, row.TenantId, row.OrganizationName, row.Destination.Email,
            row.InviterDeleted ? FormattingTexts.DeletedAccount : row.InviterName ?? row.OrganizationName,
            row.IssuedAtUtc, row.ExpiresAtUtc,
            InviterRoles: row.InviterDeleted ? [] : RoleNames(grant.InviterRoles), Companies: grant.Companies,
            Roles: RoleNames(grant.Roles), Phone: row.Destination.Phone?.Value);
    }

    private static string[] RoleNames(IReadOnlyList<string> names) =>
        [.. names.Select(RoleTexts.Name).Distinct(StringComparer.Ordinal)];

    internal static bool HashEquals(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}
