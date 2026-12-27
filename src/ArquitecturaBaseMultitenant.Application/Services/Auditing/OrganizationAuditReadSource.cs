using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Auditing;

/// <summary>La lectura de la auditoría de la organización (ADR 0074), con el mismo <see cref="IOrganizationAuditService"/> de su pantalla.</summary>
internal sealed class OrganizationAuditReadSource(IOrganizationAuditService audit) : IReadCapabilitySource
{
    internal const string Audit = "org_audit";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Audit, 1, Access.Business, [Permissions.Audit.Read], null, [new("cursor", "string"), new("fromUtc", "utc"), new("toUtc", "utc")])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/audit"],
            Screen = "business.audit",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Audit) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not an Audit capability.");
        var result = await audit.ListAsync(new ListOrganizationAuditRequest
        {
            After = arguments.Text("cursor"),
            Limit = CapabilityLimits.PageRows,
            Period = "all",
            FromUtc = arguments.Instant("fromUtc"),
            ToUtc = arguments.Instant("toUtc"),
        }, cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
