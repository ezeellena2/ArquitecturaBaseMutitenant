using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La lectura de la auditoría de seguridad de Plataforma (ADR 0074), con el mismo <see cref="IPlatformAuditService"/> de su pantalla.</summary>
internal sealed class PlatformSecurityReadSource(IPlatformAuditService audit) : IReadCapabilitySource
{
    internal const string Security = "platform_security";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Security, 1, Access.Platform, [PlatformPermissions.Audit.Read], null, [new("cursor", "string"), new("fromUtc", "utc"), new("toUtc", "utc")])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/audit"],
            Screen = "platform.audit",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Security) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform security capability.");
        var result = await audit.ListAsync(new ListPlatformAuditRequest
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
