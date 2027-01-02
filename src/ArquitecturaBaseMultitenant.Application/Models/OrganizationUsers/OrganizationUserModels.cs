using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;

public enum OrganizationUserState
{
    Active,
    PendingDeletion,
    Invited,
    Expired,
    Inactive,
}

public sealed record ListOrganizationUsersRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["displayName", "email", "state", "invitationDelivery", "invitationExpiresAtUtc", "createdAtUtc"];
    public OrganizationUserState? State { get; init; }
    public Guid? CompanyId { get; init; }
    /// <summary>Internal typed assignment filter; not exposed by the HTTP adapter.</summary>
    public Guid? RoleId { get; init; }
    public bool WithoutCompany { get; init; }
    /// <summary>Vista previa interna de Inicio, ordenada por el instante del pendiente.</summary>
    public bool PendingPreview { get; init; }
    /// <summary>Solo invitaciones resolubles exclusivamente desde la empresa indicada; no se expone por HTTP.</summary>
    public bool OnlyCompanyInvitations { get; init; }
}

public sealed record OrganizationUserRoleRow(Guid Id, string Name, bool IsSystemRole, RoleScope Scope,
    Guid? CompanyId);

public sealed record OrganizationUserCompanyRow(Guid CompanyId, string CompanyName,
    CompanyMembershipStatus Status, IReadOnlyList<OrganizationUserRoleRow> Roles, CompanyStatus? CompanyStatus = null);

/// <summary>
/// Una persona de la organización; <c>State</c> lo calcula el reader en SQL (OrganizationUserStatePolicy).
/// <c>InvitationDelivery</c> es el estado de entrega de la invitación pendiente, derivado de la cola al leer (B6).
/// </summary>
public sealed record OrganizationUserRow(Guid MemberId, Guid? UserId, string DisplayName, Email? Email,
    bool HasManagedEmail, OrganizationUserState State, Guid? InvitationId, DateTime? InvitationIssuedAtUtc,
    DateTime? InvitationExpiresAtUtc, IReadOnlyList<OrganizationUserRoleRow> Roles,
    IReadOnlyList<OrganizationUserCompanyRow> Companies, uint Version, DateTime CreatedAtUtc,
    DateTime? DeletionScheduledForUtc, DateTime? DeletionRequestedAtUtc = null, PhoneNumber? Phone = null,
    InvitationDeliveryStatus? InvitationDelivery = null);

/// <summary>Email es el correo verificado o el de la invitación; Phone, el teléfono de una invitación por teléfono (con Email null).</summary>
public sealed record OrganizationUserResponse(Guid MemberId, Guid? UserId, string DisplayName, Email? Email,
    OrganizationUserState State, bool HasManagedEmail, IReadOnlyList<OrganizationUserRoleRow> Roles,
    IReadOnlyList<OrganizationUserCompanyRow> Companies, Guid? InvitationId,
    DateTime? InvitationIssuedAtUtc, DateTime? InvitationExpiresAtUtc, uint Version, DateTime CreatedAtUtc,
    DateTime? DeletionScheduledForUtc, PhoneNumber? Phone = null, InvitationDeliveryStatus? InvitationDelivery = null);

public sealed record OrganizationUserFilterCountsResponse(int All, int Active, int PendingDeletion,
    int Invited, int Expired, int Inactive, int? CompanyAll = null, int? WithoutCompany = null,
    IReadOnlyDictionary<Guid, int>? Companies = null);

public sealed record InviteOrganizationUserRequest(string? Email, IReadOnlyCollection<Guid>? RoleIds,
    IReadOnlyCollection<InviteCompanyRolesRequest>? Companies)
{
    public override string ToString() => nameof(InviteOrganizationUserRequest);
}

public sealed record InviteCompanyRolesRequest(Guid CompanyId, IReadOnlyCollection<Guid>? RoleIds);

/// <summary>El teléfono verificado (E.164) de un miembro; activo si el miembro y su cuenta lo están.</summary>
public sealed record MemberPhoneRow(string Phone, string? DisplayName, bool IsActive);

/// <summary>La invitación emitida y cuándo vence, para el aviso «Invitamos a … La invitación vence el …».</summary>
public sealed record OrganizationInvitationIssuedResponse(Guid InvitationId, DateTime ExpiresAtUtc);

/// <summary>Guarda roles y empresas; <c>IsActive</c> cambia el estado en la misma operación (null lo deja igual).</summary>
public sealed record UpdateOrganizationUserRequest(Guid MemberId, IReadOnlyCollection<Guid>? RoleIds,
    IReadOnlyCollection<InviteCompanyRolesRequest>? Companies, uint? Version, bool? IsActive = null);

public sealed record ChangeOrganizationUserStatusRequest(Guid MemberId, bool? IsActive, uint? Version);

/// <summary>La invitación que se reenvía: la ruta emite otra y esta deja de valer.</summary>
public sealed record ResendOrganizationInvitationRequest(Guid InvitationId);

public sealed record RemoveOrganizationUserRequest(Guid MemberId, uint? Version);
