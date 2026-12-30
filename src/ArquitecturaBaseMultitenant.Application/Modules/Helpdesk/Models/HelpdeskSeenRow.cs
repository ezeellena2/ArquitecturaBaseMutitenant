using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El participante se modifica dentro de la transacción que leyó el corte vigente del hilo.</summary>
public sealed record HelpdeskSeenRow(HelpdeskParticipant Participant, long ConversationRevision);
