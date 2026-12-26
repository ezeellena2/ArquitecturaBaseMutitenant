using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Señal de Plataforma: cambió algo que decide si salen las difusiones de <paramref name="OrganizationId"/> (el módulo, la organización, un
/// número o una plantilla), y se puede dejar desde cualquier alcance. Sin organización reparte una para cada una de las que tienen alguna
/// abierta: al arrancar una copia, al volver RabbitMQ y cuando Plataforma acorta la vigencia.
/// </summary>
/// <param name="OrganizationId">La organización, o null para repartir.</param>
/// <param name="Rearm">Que la organización vuelva a dejar también el inicio y el cierre de cada una, por si se perdieron.</param>
/// <param name="After">La última organización de la página anterior.</param>
/// <param name="TenantId">Siempre null: corre como Plataforma.</param>
public sealed record RecheckWhatsAppBroadcasts(Guid? OrganizationId = null, bool Rearm = false, Guid? After = null, Guid? TenantId = null)
    : IQueuedMessage;
