using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Cambió un horario guardado o, con número, alguien pidió una corrida. El consumidor vuelve a leer lo que haya ahora.</summary>
public sealed record ApplyScheduledJobs(long? RunNumber = null) : IQueuedMessage
{
    public Guid? TenantId => null;
}
