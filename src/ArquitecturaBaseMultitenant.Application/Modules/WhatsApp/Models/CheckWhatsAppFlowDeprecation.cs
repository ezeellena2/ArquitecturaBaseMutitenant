using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Qué mira una señal del retiro de Flows.</summary>
public enum WhatsAppFlowDeprecationSignal
{
    /// <summary>
    /// La organización entera, por páginas: marca lo que ya no se usa, procesa lo vencido y vuelve a agendar lo que espera con fecha. Es
    /// también lo que significa un mensaje de la versión anterior, que no trae este dato.
    /// </summary>
    Organization,

    /// <summary>Las versiones de un formulario, después de un cambio en Formularios.</summary>
    Form,

    /// <summary>Lo ya marcado que venció o que esperaba una respuesta.</summary>
    Due,
}

/// <summary>
/// Retoma el retiro en Meta de los Flows que ya no se usan (<c>whatsapp.check-flow-deprecation</c>, KAN-440 y trabajo 13), sin datos
/// personales. La guarda la transacción que deja algo por hacer, y quien la consume vuelve a mirar cada fila bajo su bloqueo: una
/// repetida, vieja o de más termina sin efecto. Una copia de la versión anterior ignora lo que no conoce y mira la organización entera.
/// </summary>
/// <param name="TenantId">La organización. Null es de Plataforma: reparte una por organización con algo abierto.</param>
/// <param name="Kind">Qué mira.</param>
/// <param name="FormId">El formulario, con <see cref="WhatsAppFlowDeprecationSignal.Form"/>.</param>
/// <param name="After">Desde dónde sigue la página, que siempre crece.</param>
/// <param name="DueUtc">La fecha que espera, con <see cref="WhatsAppFlowDeprecationSignal.Due"/>: si llega antes, se vuelve a agendar.</param>
public sealed record CheckWhatsAppFlowDeprecation(
    Guid? TenantId,
    WhatsAppFlowDeprecationSignal Kind = WhatsAppFlowDeprecationSignal.Organization,
    Guid? FormId = null,
    Guid? After = null,
    DateTime? DueUtc = null) : IQueuedMessage;
