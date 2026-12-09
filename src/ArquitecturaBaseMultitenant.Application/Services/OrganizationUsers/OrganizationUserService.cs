using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>Administra miembros e invitaciones sin alterar la cuenta global ni otras organizaciones.</summary>
internal sealed class OrganizationUserService(
    IOrganizationUserReader reader,
    IRequestValidator validator,
    ICurrentUser currentUser,
    OrganizationUserAssignmentWriter assignments,
    OrganizationUserInvitationWriter invitations,
    OrganizationUserEditor editor,
    OrganizationUserStatusEditor statusEditor,
    OrganizationUserRemover remover,
    IPermissionService permissions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<OrganizationUserService> logger) : IOrganizationUserService
{
    public Task<Result<PagedResult<OrganizationUserResponse>>> ListAsync(ListOrganizationUsersRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "ListOrganizationUsers", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await reader.ListAsync(request, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            return Result.Success(page.Map(ToResponse));
        });
    }

    public Task<Result<OrganizationUserFilterCountsResponse>> GetFilterCountsAsync(
        ListOrganizationUsersRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "GetOrganizationUserFilterCounts", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return Result.Success(await reader.CountFiltersAsync(request,
                timeProvider.GetUtcNow().UtcDateTime, cancellationToken));
        });
    }

    public Task<Result<OrganizationUserResponse>> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<OrganizationUserResponse>(logger, timeProvider, "GetOrganizationUser", async () =>
        {
            var row = await reader.FindByIdAsync(memberId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            return row is null ? MemberErrors.NotFound : ToResponse(row);
        });

    public Task<Result<OrganizationInvitationIssuedResponse>> InviteAsync(InviteOrganizationUserRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "InviteOrganizationUser", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var inviterId = currentUser.UserId;
            var credentialId = currentUser.IntegrationCredentialId;
            if (inviterId == Guid.Empty || credentialId == Guid.Empty || inviterId.HasValue == credentialId.HasValue)
                return AccessErrors.NotMember;
            var desired = await assignments.ValidateAsync(request.RoleIds!, request.Companies!, cancellationToken);
            if (desired.IsFailure) return desired.Error;
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(
                    ct => invitations.InviteAsync(request, desired.Value, inviterId, credentialId, ct), CommitPolicy.OnSuccess,
                    cancellationToken);
            }
            catch (ForeignKeyViolationException exception)
                when (exception.ConstraintName == ForeignKeys.RoleAssignmentRole)
            {
                // Otro pedido borró un rol después de controlarlo y antes del commit.
                return RoleErrors.NotFound;
            }
        });
    }

    public Task<Result<Guid>> ResendInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "ResendOrganizationInvitation", async () =>
        {
            if (invitationId == Guid.Empty) return InvitationErrors.Invalid;
            return await unitOfWork.ExecuteInTransactionAsync(
                ct => invitations.ResendAsync(invitationId, company: null, ct), CommitPolicy.OnSuccess,
                cancellationToken);
        });

    public Task<Result> RevokeInvitationAsync(Guid invitationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RevokeOrganizationInvitation", async () =>
        {
            if (invitationId == Guid.Empty) return InvitationErrors.Invalid;
            return await unitOfWork.ExecuteInTransactionAsync(
                ct => invitations.RevokeAsync(invitationId, company: null, ct), CommitPolicy.OnSuccess,
                cancellationToken);
        });

    public Task<Result<Guid>> ResendCompanyInvitationAsync(Guid companyId, Guid invitationId,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "ResendCompanyInvitation", async () =>
        {
            if (companyId == Guid.Empty || invitationId == Guid.Empty) return InvitationErrors.NotFound;
            var company = await CompanyScopeAsync(companyId, cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync(
                ct => invitations.ResendAsync(invitationId, company, ct), CommitPolicy.OnSuccess,
                cancellationToken);
        });

    public Task<Result> RevokeCompanyInvitationAsync(Guid companyId, Guid invitationId,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RevokeCompanyInvitation", async () =>
        {
            if (companyId == Guid.Empty || invitationId == Guid.Empty) return InvitationErrors.NotFound;
            var company = await CompanyScopeAsync(companyId, cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync(
                ct => invitations.RevokeAsync(invitationId, company, ct), CommitPolicy.OnSuccess,
                cancellationToken);
        });

    // Con users.invite, desde la empresa se resuelve toda invitación que la incluye; sin él, solo las que son
    // únicamente de ella (decisión 100). Se pregunta antes de la transacción, como la autorización de la ruta.
    private async Task<CompanyInvitationScope> CompanyScopeAsync(Guid companyId,
        CancellationToken cancellationToken) =>
        new(companyId, currentUser.UserId is { } userId
            && await permissions.HasPermissionAsync(userId, Permissions.Users.Invite, cancellationToken));

    public Task<Result<VersionResponse>> UpdateAsync(UpdateOrganizationUserRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "UpdateOrganizationUser", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var desired = await assignments.ValidateAsync(request.RoleIds!, request.Companies!, cancellationToken);
            if (desired.IsFailure) return desired.Error;
            try
            {
                return VersionResponse.Of(await unitOfWork.ExecuteInTransactionAsync(
                    ct => editor.UpdateAsync(request, desired.Value, currentUser.UserId, ct), CommitPolicy.OnSuccess,
                    cancellationToken));
            }
            catch (ForeignKeyViolationException exception)
                when (exception.ConstraintName == ForeignKeys.RoleAssignmentRole)
            {
                return RoleErrors.NotFound;
            }
        });
    }

    public Task<Result<VersionResponse>> ChangeStatusAsync(ChangeOrganizationUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "ChangeOrganizationUserStatus", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return VersionResponse.Of(await unitOfWork.ExecuteInTransactionAsync(
                ct => statusEditor.ChangeStatusAsync(request, currentUser.UserId, ct), CommitPolicy.OnSuccess,
                cancellationToken));
        });
    }

    public Task<Result> RemoveAsync(Guid memberId, uint? version, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RemoveOrganizationUser", async () =>
        {
            if (memberId == Guid.Empty || version is null) return UserErrors.NotFound;
            return await unitOfWork.ExecuteInTransactionAsync(ct => remover.RemoveAsync(memberId, version.Value, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    private static OrganizationUserResponse ToResponse(OrganizationUserRow row) => new(row.MemberId, row.UserId,
        row.DisplayName.Length == 0 ? row.Email?.DisplayValue ?? row.Phone?.Value ?? string.Empty : row.DisplayName, row.Email,
        row.State, row.HasManagedEmail,
        [.. row.Roles.Select(Translate)],
        [.. row.Companies.Select(company => company with { Roles = [.. company.Roles.Select(Translate)] })],
        row.InvitationId, row.InvitationIssuedAtUtc, row.InvitationExpiresAtUtc, row.Version, row.CreatedAtUtc,
        row.DeletionScheduledForUtc, row.Phone, row.InvitationDelivery);

    private static OrganizationUserRoleRow Translate(OrganizationUserRoleRow role) => role with
    {
        Name = RoleTexts.Name(role.Name),
    };
}
