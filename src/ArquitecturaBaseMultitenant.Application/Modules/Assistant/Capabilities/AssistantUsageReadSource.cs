using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>La lectura del uso del Asistente en Plataforma (ADR 0074), con el mismo <see cref="IAssistantUsageService"/> de su pantalla.</summary>
internal sealed class AssistantUsageReadSource(IAssistantUsageService usage) : IReadCapabilitySource
{
    internal const string Usage = "platform_assistant_usage";

    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Usage, 1, Access.Platform, [PlatformPermissions.Assistant.Read], null, [new("month", "month", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/assistant/usage"],
            Screen = "platform.assistant.usage",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Usage) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not the assistant usage capability.");
        var result = await usage.ListPlatformAsync(new PlatformAssistantUsageRequest(arguments.Text("month"), arguments.Page, arguments.PageSize), cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
