using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La lectura de las recuperaciones pendientes de Plataforma (ADR 0074), con el mismo <see cref="IPlatformRecoveryService"/> de su pantalla.</summary>
internal sealed class PlatformRecoveryReadSource(IPlatformRecoveryService recoveries) : IReadCapabilitySource
{
    internal const string Recoveries = "platform_recoveries";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Recoveries, 1, Access.Platform, [PlatformPermissions.Recoveries.Manage], null,
            [new("status", "string", true, [nameof(AccountRecoveryStatus.Pending)]), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/recoveries/paged"],
            Screen = "platform.recoveries",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Recoveries) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform recoveries capability.");
        var result = await recoveries.ListAsync(new ListPlatformRecoveriesRequest
        {
            Status = AccountRecoveryStatus.Pending,
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
