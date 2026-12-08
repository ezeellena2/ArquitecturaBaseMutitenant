using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Mensaje durable (<c>forms.execute-publication</c>, <c>runsAsPlatform</c>, cola dedicada <c>forms</c>, ADR 0076 §4 y
/// KAN-427) que dispara un paso de la publicación <paramref name="PublicationId"/> entrando por el actor persistido en la fila.
/// </summary>
public sealed record ExecuteFormPublication(Guid PublicationId, Guid? TenantId = null) : IQueuedMessage;
