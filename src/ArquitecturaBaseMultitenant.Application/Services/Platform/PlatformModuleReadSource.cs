using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>El catálogo no lleva datos de operadores. La bandeja y la ficha de cada organización quedan en la web.</summary>
internal sealed class PlatformModuleReadSource(IPlatformModuleService modules, IPlatformModuleRequestService requests,
    IPlatformFeatureService features, IModulePriceService prices, IModuleOverrideService limits)
    : IReadCapabilitySource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new("platform_modules", 1, Access.Platform, [PlatformPermissions.Modules.Read], null, [])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/modules"],
            Screen = "platform.modules",
        },
        new("platform_module_requests", 1, Access.Platform, [PlatformPermissions.Modules.Read], null,
            [new("status", "string", Values: Enum.GetNames<ModuleRequestState>()), new("module", "string"),
                new("organization", "string"), CapabilityParameter.Page])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/modules/requests/paged", "GET api/platform/modules/requests/filter-counts"],
            Screen = "platform.modules.requests",
        },
        new("platform_organization_modules", 1, Access.Platform, [PlatformPermissions.Tenants.Read], null,
            [new("organizationId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/tenants/{id}/features"],
            Screen = "platform.organizations.detail",
        },
        new("platform_module_prices", 1, Access.Platform, [PlatformPermissions.Modules.Read], null,
            [new("module", "string", true), CapabilityParameter.Page])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/modules/{key}"],
            Screen = "platform.modules",
        },
        new("platform_organization_limits", 1, Access.Platform, [PlatformPermissions.Tenants.Read], null,
            [new("organizationId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/tenants/{id}/limits"],
            Screen = "platform.organizations.detail",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            "platform_modules" => await CatalogAsync(cancellationToken),
            "platform_module_requests" => await RequestsAsync(arguments, cancellationToken),
            "platform_organization_modules" => await OrganizationAsync(arguments.Id("organizationId")!.Value, cancellationToken),
            "platform_module_prices" => await PricesAsync(arguments, cancellationToken),
            "platform_organization_limits" => await LimitsAsync(arguments.Id("organizationId")!.Value, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability)),
        };
    }

    private async Task<Result<CapabilityData>> CatalogAsync(CancellationToken ct)
    {
        var result = await modules.ListAsync(ct);
        if (result.IsFailure) return result.Error;
        var data = new
        {
            Items = result.Value.Select(row => new
            {
                row.Key,
                row.Name,
                row.Description,
                row.Offered,
                row.OrganizationsOn,
                row.PendingRequests,
            }).ToArray(),
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, Array.Empty<CapabilitySubject>()));
    }

    private async Task<Result<CapabilityData>> RequestsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var result = await requests.ListRequestsAsync(new ListModuleRequestsRequest
        {
            Status = arguments.EnumValue<ModuleRequestState>("status"),
            Key = arguments.Text("module"),
            Search = arguments.Text("organization"),
            Page = arguments.Page,
            PageSize = CapabilityLimits.PageRows,
        }, ct);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = rows.Where(row => row.RequestedBy.Name is not null)
            .Select(row => CapabilitySubject.Account(row.RequestedBy.Id, row.RequestedBy.Name)).ToArray();
        var data = new
        {
            Items = rows.Select(row => new
            {
                row.OrganizationName,
                row.OrganizationSlug,
                OrganizationStatus = row.OrganizationStatus.ToString(),
                row.Key,
                row.ModuleName,
                State = row.State.ToString(),
                row.RequestedBy,
                row.RequestedAtUtc,
                row.On,
                row.EndsOn,
                row.Offered,
                Previous = row.Previous is { } previous ? new
                {
                    State = previous.State.ToString(),
                    previous.DecidedAtUtc,
                    previous.ExpiresOn,
                    previous.PublicReason,
                } : null,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, subjects));
    }

    private async Task<Result<CapabilityData>> OrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        var result = await features.ListAsync(organizationId, ct);
        if (result.IsFailure) return result.Error;
        var data = new
        {
            Items = result.Value.Select(row => new
            {
                row.Key,
                row.Name,
                row.On,
                row.EndsOn,
                Sources = row.Rows.Select(grant => new
                {
                    Source = grant.Source.ToString(),
                    grant.Active,
                    grant.Since,
                    grant.EndsOn,
                }).ToArray(),
            }).ToArray(),
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, Array.Empty<CapabilitySubject>()));
    }

    /// <summary>Sin quién publicó cada precio ni por qué: eso queda en la ficha.</summary>
    private async Task<Result<CapabilityData>> PricesAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var result = await prices.GetAsync(arguments.Text("module")!, new ListModulePricesRequest
        {
            Page = arguments.Page,
            PageSize = CapabilityLimits.PageRows,
        }, ct);
        if (result.IsFailure) return result.Error;
        var module = result.Value;
        var data = new
        {
            module.Key,
            module.Name,
            CurrentPriceId = module.CurrentPrice?.Id,
            NextPriceId = module.NextPrice?.Id,
            module.EarliestStartsOn,
            module.TimeZoneId,
            module.NoticeDays,
            Items = module.Prices.Items.Take(CapabilityLimits.PageRows).Select(row => row.Price).ToArray(),
            module.Prices.TotalCount,
            module.Prices.HasNext,
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, Array.Empty<CapabilitySubject>()));
    }

    private async Task<Result<CapabilityData>> LimitsAsync(Guid organizationId, CancellationToken ct)
    {
        var result = await limits.ListAsync(organizationId, ct);
        if (result.IsFailure) return result.Error;
        var data = new
        {
            Items = result.Value.Select(row => new
            {
                row.ModuleName,
                row.Name,
                row.Unit,
                row.PlatformMax,
                row.PlanValue,
                row.Override,
                row.ExpiresOn,
                row.Effective,
                Source = row.Source.ToString(),
            }).ToArray(),
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, Array.Empty<CapabilitySubject>()));
    }
}
