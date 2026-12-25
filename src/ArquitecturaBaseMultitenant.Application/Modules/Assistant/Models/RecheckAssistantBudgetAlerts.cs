using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Qué cambió, para volver a mirar solo los avisos del tope que eso puede destrabar.</summary>
public enum AssistantBudgetRecheck
{
    /// <summary>Un aviso: el que se creó sin a quién mandárselo, o uno de los que repartió otra señal.</summary>
    Alert,

    /// <summary>Una cuenta: verificó un correo, volvió a estar activa, entró a una organización o recibió un rol.</summary>
    Account,

    /// <summary>Una organización: volvió a estar activa o Plataforma le prendió el Asistente. Cuenta también por los correos que gestiona.</summary>
    Organization,

    /// <summary>El correo de soporte, que recibe los avisos de lo que paga Plataforma.</summary>
    SupportEmail,

    /// <summary>Todos los pendientes, al arrancar una copia.</summary>
    All,
}

/// <summary>
/// Señal para volver a mirar los avisos del tope que quedaron sin a quién mandárselos (D23). Corre en Plataforma, porque una cuenta puede
/// ser Dueña en varias organizaciones, y lleva solo referencias: quién los recibe se decide al consumirla.
/// </summary>
/// <param name="Change">Qué cambió.</param>
/// <param name="SubjectId">El aviso, la cuenta o la organización; null en los demás casos.</param>
/// <param name="After">El último aviso que repartió la página anterior.</param>
/// <param name="TenantId">Siempre null: es de Plataforma.</param>
public sealed record RecheckAssistantBudgetAlerts(AssistantBudgetRecheck Change, Guid? SubjectId = null, Guid? After = null,
    Guid? TenantId = null) : IQueuedMessage;
