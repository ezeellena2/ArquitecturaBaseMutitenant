using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

/// <summary>Consulta el asentamiento y encola un nuevo envío para un solo destinatario, en la UoW del reintento.</summary>
public interface IFormActionRecipientRetryChannel
{
    FormActionRecipientChannel Channel { get; }
    Task<bool> LockRetryAsync(FormRecord record, CancellationToken ct) => Task.FromResult(true);
    Task<FormActionRecipientDeliveryRow> ReadDeliveryAsync(FormActionRecipient recipient, CancellationToken ct);
    Task<Result<Guid>> EnqueueRetryAsync(FormActionContext context, FormActionRecipient recipient, CancellationToken ct);
}
