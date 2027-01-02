using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Las vistas de Trabajos y la ficha elegida dentro de Horarios. De los casos solo se ofrece la ayuda: su contenido no sale al modelo.</summary>
internal sealed class PlatformJobScreenSource : IAssistantScreenSource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("platform.jobs", Access.Platform, "/plataforma/trabajos")
        {
            Permissions = [PlatformPermissions.Jobs.Read],
            HelpTopics = ["platform.jobs"],
        },
        new("platform.jobs.detail", Access.Platform, "/plataforma/trabajos?trabajo={id}")
        {
            Permissions = [PlatformPermissions.Jobs.Read],
            Record = new("job", PlatformJobReadSource.Detail, 1, "jobId"),
            HelpTopics = ["platform.jobs"],
        },
        new("platform.jobs.stuck", Access.Platform, "/plataforma/trabajos/trabados")
        {
            Permissions = [PlatformPermissions.Jobs.Read],
            HelpTopics = ["platform.jobs"],
        },
        new("platform.jobs.cases", Access.Platform, "/plataforma/trabajos/casos")
        {
            Permissions = [PlatformPermissions.Jobs.Inspect],
            HelpTopics = ["platform.jobs"],
        },
        new("platform.jobs.technical", Access.Platform, "/plataforma/trabajos/tecnico")
        {
            Permissions = [PlatformPermissions.Jobs.Read],
            HelpTopics = ["platform.jobs"],
        },
    ];
}
