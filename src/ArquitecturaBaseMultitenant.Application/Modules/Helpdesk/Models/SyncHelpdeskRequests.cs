using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Un turno por organización. Ningún dato de quien pidió, del título ni de sus capturas sale a la cola.</summary>
public sealed record SyncHelpdeskRequests(Guid? TenantId, Guid? TurnId = null) : IOrganizationTurnMessage;
