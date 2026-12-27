namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>El archivo que se soltó y, si estaba a medio transcribir, la operación que todavía requiere cerrar su gasto.</summary>
public sealed record RemovedAssistantAudioRow(Guid FileId, Guid? PendingOperationId);
