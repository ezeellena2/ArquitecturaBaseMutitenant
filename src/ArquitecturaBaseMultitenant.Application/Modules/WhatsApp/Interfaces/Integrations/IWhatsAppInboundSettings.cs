namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

public interface IWhatsAppInboundSettings
{
    bool IsEnabled { get; }
    bool EnableTemplateOperationMessages => false;
    ValueTask<bool> IsEnabledAsync(CancellationToken ct) => ValueTask.FromResult(IsEnabled);
    TimeSpan LeaseLifetime { get; }
    TimeSpan RetryDelay { get; }
    int MaxAttempts { get; }
    /// <summary>Cuánto espera una entrada de una organización con el módulo apagado: no se procesa ni se descarta.</summary>
    TimeSpan PostponeDelay => TimeSpan.FromMinutes(15);
    /// <summary>Cuánto espera lo de una organización en mantenimiento o con sus datos sin responder (E10-H, K1) antes de volver a probar.</summary>
    TimeSpan PauseDelay => TimeSpan.FromMinutes(1);
    /// <summary>
    /// Lo que se le tolera a la diferencia de relojes entre dos copias al retomarlo. Es menos que la espera: así la señal de una vuelta no
    /// alcanza a la siguiente, que ya tiene la suya.
    /// </summary>
    TimeSpan PauseClockMargin => PauseDelay / 2;
}
