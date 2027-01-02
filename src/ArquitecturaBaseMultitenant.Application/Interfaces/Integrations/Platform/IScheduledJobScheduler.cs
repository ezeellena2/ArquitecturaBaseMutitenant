using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>El calendario que dispara los trabajos. Calcula turnos con las mismas reglas que aplica al dispararlos.</summary>
public interface IScheduledJobScheduler
{
    /// <summary>Los próximos turnos posteriores a un instante. Una hora que se repite cuenta una vez y una que no existe pasa a la primera válida.</summary>
    IReadOnlyList<DateTime> Next(ScheduledJobTimetable timetable, DateTime afterUtc, int count);

    /// <summary>Deja el calendario como dice lo guardado. Repetirlo no cambia nada.</summary>
    Task ApplyAsync(CancellationToken ct);

    /// <summary>Pide una vuelta ya. Decide si corre quien la empieza.</summary>
    void Trigger(string jobId);
}
