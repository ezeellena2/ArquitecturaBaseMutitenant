using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Disparo puntual sin datos personales (<c>whatsapp.trigger-broadcast</c>, KAN-440) agendado por la cola de WhatsApp al programar o
/// reanudar una difusión y para encadenar sus tandas siguientes.
/// </summary>
public sealed record TriggerWhatsAppBroadcast(Guid? TenantId, Guid BroadcastId, int? ScheduleRevision = null, bool Closing = false) : IQueuedMessage;
