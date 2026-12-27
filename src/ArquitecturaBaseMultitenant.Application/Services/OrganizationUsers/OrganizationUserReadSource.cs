using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Las lecturas de Usuarios (ADR 0074): la lista, buscar una persona, las invitaciones y «Para resolver», con el mismo
/// <see cref="IOrganizationUserService"/> y el mismo <see cref="IHomeService"/> de sus pantallas. Devuelven el modelo de la
/// pantalla sin recortar: cada canal arma lo suyo.
/// </summary>
internal sealed class OrganizationUserReadSource(IOrganizationUserService users, IHomeService home) : IReadCapabilitySource
{
    internal const string Users = "org_users";
    internal const string FindPerson = "org_find_person";
    internal const string Invitations = "org_invitations";
    internal const string Pending = "org_pending";

    /// <summary>Los dos estados de una invitación que se pueden pedir, por su nombre en la herramienta.</summary>
    internal const string PendingInvitation = "Pending";
    internal const string ExpiredInvitation = "Expired";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Users, 1, Access.Business, [Permissions.Users.Read], null,
            [new("status", "string", Values: Enum.GetNames<OrganizationUserState>()), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(FindPerson, 1, Access.Business, [Permissions.Users.Read], null,
            [new("search", "string", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(Invitations, 1, Access.Business, [Permissions.Users.Read], null,
            [new("status", "string", true, [PendingInvitation, ExpiredInvitation]), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(Pending, 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/home"],
            Screen = null,
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Users => await ListAsync(new() { State = arguments.EnumValue<OrganizationUserState>("status"), Page = arguments.Page, PageSize = arguments.PageSize }, cancellationToken),
            FindPerson => await ListAsync(new() { Search = arguments.Text("search"), Page = arguments.Page, PageSize = arguments.PageSize }, cancellationToken),
            Invitations => await ListAsync(new()
            {
                State = arguments.Text("status") == PendingInvitation ? OrganizationUserState.Invited : OrganizationUserState.Expired,
                Page = arguments.Page,
                PageSize = arguments.PageSize,
            }, cancellationToken),
            Pending => await PendingAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Users capability."),
        };
    }

    private async Task<Result<CapabilityData>> PendingAsync(CancellationToken ct)
    {
        var result = await home.GetAsync(ct);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value.Pending);
    }

    private async Task<Result<CapabilityData>> ListAsync(ListOrganizationUsersRequest request, CancellationToken ct)
    {
        var result = await users.ListAsync(request, ct);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
