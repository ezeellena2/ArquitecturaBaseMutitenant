using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Consumidor de <see cref="ExecuteFormPublication"/> sobre la cola dedicada <c>forms</c> (KAN-427, ADR 0076 §4).
/// </summary>
public interface IFormPublicationExecutionService : IQueuedMessageConsumer<ExecuteFormPublication>;
