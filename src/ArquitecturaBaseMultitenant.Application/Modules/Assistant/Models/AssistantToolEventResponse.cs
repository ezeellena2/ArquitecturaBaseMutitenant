namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Evento de progreso de una herramienta en el stream SSE: conserva <c>LabelKey</c> por convivencia y manda <c>Label</c> ya traducido.</summary>
public sealed record AssistantToolEventResponse(Guid TurnId, string ToolKey, AssistantToolState State, string LabelKey, string? Label = null);
