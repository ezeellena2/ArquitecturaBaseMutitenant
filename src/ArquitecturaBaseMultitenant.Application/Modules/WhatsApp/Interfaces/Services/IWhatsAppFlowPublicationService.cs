using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Fases durables con una sola UoW cada una para publicar o verificar los vínculos de un Flow por cuenta de WhatsApp Business (E14, §6.4 y B6).
/// Ningún método llama a Meta adentro de su transacción.
/// </summary>
public interface IWhatsAppFlowPublicationService
{
    Task<Result<IReadOnlyList<WhatsAppFlowBindingRow>>> PrepareAsync(
        Guid publicationId,
        StructuredFormVersion version,
        IReadOnlyList<string> wabaIds,
        CancellationToken cancellationToken);

    Task<Result> BeginStepAsync(Guid bindingId, WhatsAppFlowPublicationStep step, CancellationToken cancellationToken);

    Task<Result<WhatsAppFlowStepResult>> CompleteStepAsync(Guid bindingId, WhatsAppFlowStepCompletion completion,
        CancellationToken cancellationToken);

    Task<Result> ResolveAsync(Guid publicationId, bool published, CancellationToken cancellationToken);
}
