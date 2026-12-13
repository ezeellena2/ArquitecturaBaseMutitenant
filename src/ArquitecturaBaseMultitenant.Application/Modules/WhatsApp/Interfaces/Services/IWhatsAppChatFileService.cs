using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Las descargas de los archivos del chat, como trabajo del turno de cada organización (ADR 0080).</summary>
public interface IWhatsAppChatFileService : IOrganizationTurnWork<DownloadChatMedia>
{
    /// <summary>
    /// El rescate: encola el turno del alcance activo si no tiene otro vigente (<see cref="IOrganizationTurnQueue"/>); con la
    /// marca de otro turno, no hace nada.
    /// </summary>
    Task<Result> ResumeTurnAsync(CancellationToken ct);
}
