using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Al arrancar avisa una vez si esta copia no puede recibir videos. Nunca impide el arranque: el resto de Soporte sigue.</summary>
internal sealed partial class HelpdeskVideoToolsBootstrap(IVideoSanitizer videos, ILogger<HelpdeskVideoToolsBootstrap> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (videos.Status is var status and not VideoToolStatus.Ready) LogUnavailable(logger, status);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Support videos are not offered: FFmpeg and FFprobe are {Status}. Set Files:VideoToolDirectory to the absolute folder that holds both")]
    private static partial void LogUnavailable(ILogger logger, VideoToolStatus status);
}
