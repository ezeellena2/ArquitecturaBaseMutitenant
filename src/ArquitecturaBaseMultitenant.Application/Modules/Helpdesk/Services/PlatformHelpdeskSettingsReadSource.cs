using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Los topes de Soporte con su versión, para contestarle al operador y prepararle un cambio (B8c). Usa las unidades de la pantalla.
/// Los presupuestos de la clasificación quedan en la pantalla, que los lee con la conexión del proveedor.
/// </summary>
internal sealed class PlatformHelpdeskSettingsReadSource(IHelpdeskSettingsReader settings) : IReadCapabilitySource
{
    internal const string Settings = "platform_helpdesk_settings";

    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Settings, 1, Access.Platform, [PlatformPermissions.Settings.Manage], null, [])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople
                .Without(CapabilityChannel.WhatsApp, "El operador requiere la vinculación de Plataforma de E5.")
                .Without(CapabilityChannel.Mcp, "El operador requiere E5 y la autorización personal de P5."),
            Routes = ["GET api/platform/helpdesk/settings"],
            Screen = "platform.helpdesk.settings",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        var current = await settings.FindAsync(cancellationToken) ?? HelpdeskSettingsResponse.Defaults;
        var value = new PlatformHelpdeskLimits(current.RequestsPerHour, current.DailyIncidentLimit, current.MaxCaptures,
            current.MaxCaptureMegabytes, current.VideoMaxBytes / HelpdeskSettingsLimits.VideoMegabyte,
            current.VideoMaxDurationSeconds / HelpdeskSettingsLimits.VideoMinute, current.VideoGrantsPerHour,
            current.ConfirmationDays, current.ClosedRetentionDays, current.InactiveRetentionDays, current.Version);
        return CapabilityValue.Of(value, new(value, [])
        {
            Recheck = CapabilityReadCheck.For<PlatformHelpdeskSettingsReadSource>(capability, arguments,
                data => data is CapabilityValue<PlatformHelpdeskLimits> next && next.Value == value),
        });
    }
}
