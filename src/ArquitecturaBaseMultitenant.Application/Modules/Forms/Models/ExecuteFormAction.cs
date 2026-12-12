using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Despierta una acción sellada dentro de su organización. Los datos se leen de la ejecución bajo RLS.</summary>
public sealed record ExecuteFormAction(Guid? TenantId, Guid ExecutionId) : IQueuedMessage;

/// <summary>Consulta el resultado incierto de una ejecución sin despachar nuevamente su efecto.</summary>
public sealed record ReconcileFormAction(Guid? TenantId, Guid ExecutionId) : IQueuedMessage;

/// <summary>Emite como máximo un aviso a quien cargó una respuesta cuya regla se frenó.</summary>
public sealed record NotifyStalledFormAction(Guid? TenantId, Guid ExecutionId) : IQueuedMessage;
