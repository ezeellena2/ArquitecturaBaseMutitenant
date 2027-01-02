using System.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Trabajo recurrente de Hangfire que corre una sola vez entre copias y nunca se superpone consigo mismo (ADR 0076 §5).
/// Si recorre organizaciones, usa <c>TenantJobRunner</c>.
/// </summary>
public interface IScheduledJob
{
    static abstract string Id { get; }

    static abstract string Function { get; }

    static abstract ResourceManager Texts { get; }

    static abstract string Cron { get; }

    /// <summary>
    /// Los modos que un operador puede elegir. Vacío, el horario lo fija el código y no se corre a pedido. Solo se habilita un trabajo con
    /// horario diario y con su fila de la matriz por tarea cumplida.
    /// </summary>
    static virtual IReadOnlyList<ScheduledJobMode> AllowedModes => [];

    Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken);
}
