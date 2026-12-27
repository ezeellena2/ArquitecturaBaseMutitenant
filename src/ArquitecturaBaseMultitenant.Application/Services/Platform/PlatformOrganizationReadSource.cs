using System.Resources;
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

/// <summary>Las lecturas de las organizaciones de Plataforma (ADR 0074): la lista por estado y buscar una, con el mismo <see cref="ITenantAdministrationService"/>.</summary>
internal sealed class PlatformOrganizationReadSource(ITenantAdministrationService tenants) : IReadCapabilitySource
{
    internal const string Organizations = "platform_organizations";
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
        var request = capability.Key switch
        {
            Organizations => new ListPlatformTenantsRequest { Status = arguments.EnumValue<TenantStatus>("status"), Page = arguments.Page, PageSize = arguments.PageSize },
            Find => new ListPlatformTenantsRequest { Search = arguments.Text("search"), Page = arguments.Page, PageSize = arguments.PageSize },
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform organizations capability."),
        };
        var result = await tenants.ListAsync(request, cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
