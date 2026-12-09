namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante del despertador de un solo paso al iniciar el host (<see cref="BackgroundWakeupBootstrap"/>) y de la única red de
/// seguridad cada 15 minutos (<see cref="BackgroundSafetyNetJob"/>, enmienda 2026-12-08 a ADR 0076, KAN-472). En reposo ejecuta a
/// lo sumo una lectura liviana sin abrir transacción ni emitir registros informativos.
/// </summary>
public interface IBackgroundSafetyNetParticipant
{
    Task RunAsync(bool isStartup, CancellationToken cancellationToken);
}
