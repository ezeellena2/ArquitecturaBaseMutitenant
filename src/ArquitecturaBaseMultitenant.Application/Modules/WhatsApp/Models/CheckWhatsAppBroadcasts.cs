using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// El aviso que vuelve a mirar todas las difusiones de una organización (trabajo 12): saca de la cola lo que no puede salir y manda lo que le
/// toca, la que más espera primero. Lo deja lo que puede soltar una espera, y la propia difusión cuando se llena el cupo diario, para la hora
/// en que se libera un lugar. Usa la marca del turno (ADR 0080): la organización tiene a lo sumo uno sin empezar, y vale el más temprano.
/// </summary>
/// <param name="TenantId">La organización.</param>
/// <param name="TurnId">Su marca del turno.</param>
/// <param name="LimitFailures">
/// Cuántas revisiones seguidas Meta no dijo el tope de algún número. Viaja en la que se deja para volver a probar: vale entre copias y reinicios,
/// y la de un cambio, que la reemplaza, empieza de cero.
/// </param>
/// <param name="Rearm">
/// Primero vuelve a dejar los avisos con fecha, el inicio y el cierre de cada una, y después pide la revisión. Va sin marca: una revisión que ya
/// esperaba no los deja.
/// </param>
public sealed record CheckWhatsAppBroadcasts(Guid? TenantId, Guid? TurnId = null, int LimitFailures = 0, bool Rearm = false)
    : IOrganizationTurnMessage;
