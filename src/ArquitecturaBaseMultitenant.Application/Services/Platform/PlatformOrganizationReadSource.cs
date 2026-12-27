using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Las lecturas de las organizaciones de Plataforma (ADR 0074): la lista por estado, buscar una y la ficha completa, con el mismo
/// <see cref="ITenantAdministrationService"/> de sus pantallas.
/// </summary>
internal sealed class PlatformOrganizationReadSource(ITenantAdministrationService tenants) : IReadCapabilitySource
{
    internal const string Organizations = "platform_organizations";
    internal const string Organization = "platform_organization";
    internal const string Find = "platform_find_organization";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Organizations, 1, Access.Platform, [PlatformPermissions.Tenants.Read], null,
            [new("status", "string", Values: Enum.GetNames<TenantStatus>()), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/tenants/paged"],
            Screen = "platform.organizations",
        },
        new(Organization, 1, Access.Platform, [PlatformPermissions.Tenants.Read], null,
            [new("organizationId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/tenants/{id}"],
            Screen = "platform.organizations.detail",
        },
        new(Find, 1, Access.Platform, [PlatformPermissions.Tenants.Read], null,
            [new("search", "string", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/tenants/paged"],
            Screen = "platform.organizations",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key == Organization)
            return await FindByIdAsync(arguments.Id("organizationId")!.Value, cancellationToken);

        var request = capability.Key switch
        {
            Organizations => new ListPlatformTenantsRequest { Status = arguments.EnumValue<TenantStatus>("status"), Page = arguments.Page, PageSize = arguments.PageSize },
            Find => new ListPlatformTenantsRequest { Search = arguments.Text("search"), Page = arguments.Page, PageSize = arguments.PageSize },
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform organizations capability."),
        };
        var result = await tenants.ListAsync(request, cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value, ProjectList(result.Value));
    }

    private async Task<Result<CapabilityData>> FindByIdAsync(Guid organizationId, CancellationToken ct)
    {
        var result = await tenants.FindAsync(organizationId, ct);
        if (result.IsFailure) return result.Error;
        var detail = result.Value;
        var subjects = detail.Owners
            .Where(owner => owner.Id != Guid.Empty && !owner.DeletionStarted)
            .Select(owner => CapabilitySubject.Account(owner.Id, owner.DisplayName, owner.Email?.DisplayValue))
            .ToArray();
        return CapabilityValue.Of(detail, new CapabilityAssistantProjection(new
        {
            detail.Id,
            detail.Name,
            detail.Slug,
            Status = detail.Status.ToString(),
            Source = detail.Source.ToString(),
            detail.CreatedAtUtc,
            detail.CompanyCount,
            detail.MemberCount,
            Owners = detail.Owners.Select(owner => new
            {
                owner.Id,
                DisplayName = owner.DeletionStarted ? FormattingTexts.DeletedAccount : owner.DisplayName,
                Email = owner.DeletionStarted ? null : owner.Email?.DisplayValue,
                IdentityStatus = owner.IdentityStatus.ToString(),
                MembershipStatus = owner.MembershipStatus.ToString(),
                owner.LastSignInAtUtc,
            }).ToArray(),
            detail.LastStateChange,
            Partial = false,
        }, subjects));
    }

    private static CapabilityAssistantProjection ProjectList(PagedResult<PlatformTenantResponse> page) =>
        new(new
        {
            Items = page.Items.Take(CapabilityLimits.PageRows).Select(row => new
            {
                row.Id,
                row.Name,
                row.Slug,
                Status = row.Status.ToString(),
                Source = row.Source.ToString(),
                row.CreatedAtUtc,
                row.CompanyCount,
                row.MemberCount,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, Array.Empty<CapabilitySubject>());
}
