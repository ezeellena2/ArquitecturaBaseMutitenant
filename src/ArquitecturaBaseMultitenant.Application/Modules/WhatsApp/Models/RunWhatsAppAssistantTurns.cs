using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// El turno del asistente de una organización en <c>whatsappassistant</c> (ADR 0080): lo pendiente es la ráfaga de cada chat,
/// en <c>WhatsAppChats</c>, y el sobre lleva solo la organización, el id del turno y su carril (<see cref="IOrganizationTurnQueue"/>): una
/// organización corre hasta 4 turnos del bot a la vez, que se reparten las ráfagas con <c>FOR UPDATE SKIP LOCKED</c>.
/// Reemplaza al sobre por ráfaga <see cref="RunWhatsAppAssistantTurn"/>, que esta versión ya no publica.
/// </summary>
public sealed record RunWhatsAppAssistantTurns(Guid? TenantId, Guid? TurnId = null, int Lane = 0) : IOrganizationTurnMessage;
