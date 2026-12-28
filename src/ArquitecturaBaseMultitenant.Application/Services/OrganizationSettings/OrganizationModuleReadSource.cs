using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Estado y último pedido por módulo. Comparte la consulta de la página y omite identificadores y versiones del pedido.</summary>
internal sealed class OrganizationModuleReadSource(IOrganizationModuleService modules, ITenantSettingsReader settings)
    : IReadCapabilitySource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new("org_modules", 1, Access.Business, [Permissions.Modules.Read], null, [new("module", "string")])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/modules"],
            Screen = "business.modules",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var result = await modules.ListAsync(arguments.Text("module"), cancellationToken);
        if (result.IsFailure) return result.Error;
        var organization = await settings.FindCurrentAsync(cancellationToken);
        if (organization is null) return SettingsErrors.TenantNotFound;
        var data = new
        {
            TimeZoneId = organization.DefaultTimeZoneId,
            Items = result.Value.Select(row => new
            {
                row.Key,
                row.Name,
                row.Description,
                row.WhenOff,
                State = row.State.ToString(),
                row.Available,
                CanUseNow = row.State == OrganizationModuleState.On && row.Available,
                row.EndsOn,
                row.EndedOn,
                EndedBy = row.EndedBy?.ToString(),
                Sources = row.Sources.Select(grant => new { Source = grant.Source.ToString(), grant.EndsOn }).ToArray(),
                row.Offered,
                OrganizationCanRequest = OrganizationModuleStatePolicy.CanRequest(row),
                CanRequest = row.Can.Contains("request"),
                Request = row.Request is { } request ? new
                {
                    State = request.State.ToString(),
                    request.RequestedAtUtc,
                    request.DecidedAtUtc,
                    request.PublicReason,
                } : null,
            }).ToArray(),
            Partial = false,
        };
        return CapabilityValue.Of(data, new CapabilityAssistantProjection(data, Array.Empty<CapabilitySubject>()));
    }
}
