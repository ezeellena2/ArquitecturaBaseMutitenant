using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Intenta una sola propuesta de la lectura inicial, aun si el mensaje se entrega dos veces.</summary>
public sealed record AutoLoadFormDocument(Guid? TenantId, Guid DocumentId, Guid ChannelId, DateTime ProposedAtUtc,
    IReadOnlyList<Guid>? SpreadsheetDocumentIds = null, int? SpreadsheetTotalRows = null) : IQueuedMessage;
