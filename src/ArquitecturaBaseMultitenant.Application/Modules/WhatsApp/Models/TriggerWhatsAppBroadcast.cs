using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Disparo puntual sin datos personales (<c>whatsapp.trigger-broadcast</c>, KAN-440) agendado por la cola de WhatsApp al programar o
/// reanudar una difusión y para encadenar sus tandas siguientes.
/// </summary>
/// <param name="TenantId">La organización.</param>
/// <param name="BroadcastId">La difusión.</param>
/// <param name="ScheduleRevision">La programación para la que se dejó: con otra vigente no hace nada. Null en los de la versión anterior.</param>
/// <param name="Closing">El que llega con el plazo: cierra y retira lo que no salió, sin mandar nada.</param>
/// <param name="LimitFailures">
/// Cuántas veces seguidas Meta no dijo el tope de esta difusión. Viaja en el aviso que la vuelve a probar: vale entre copias y reinicios.
/// </param>
public sealed record TriggerWhatsAppBroadcast(Guid? TenantId, Guid BroadcastId, int? ScheduleRevision = null, bool Closing = false,
    int LimitFailures = 0) : IQueuedMessage;
