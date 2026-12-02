using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Cuenta las consultas en Plataforma que esperan ser tomadas sin traer el listado completo.</summary>
internal sealed class PlatformWhatsAppUntakenService(IWhatsAppConversationReader reader, TimeProvider clock,
    ILogger<PlatformWhatsAppUntakenService> logger) : IPlatformWhatsAppUntakenService
{
    public Task<Result<WhatsAppPlatformUntakenResponse>> GetUntakenAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppPlatformUntakenResponse>(logger, clock, "PlatformWhatsAppUntakenGet", async () =>
            new WhatsAppPlatformUntakenResponse(await reader.CountAsync(null, true, cancellationToken)));
}
