namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>Los plazos y topes de la cola de entrada. Es un puerto porque los lee de la configuración, que vive en Infrastructure.</summary>
public interface IWhatsAppInboundSettings
{
    bool IsEnabled { get; }
    bool EnableTemplateOperationMessages => false;
    ValueTask<bool> IsEnabledAsync(CancellationToken ct) => ValueTask.FromResult(IsEnabled);
    TimeSpan LeaseLifetime { get; }
    TimeSpan RetryDelay { get; }
    int MaxAttempts { get; }
    /// <summary>
    /// Cuánto espera una entrada de una organización con el módulo apagado o en mantenimiento (E10-H, K1): no se procesa ni se descarta. Avisa
    /// quien lo prende o lo termina, así que es el resguardo por si se pierde su señal.
    /// </summary>
    TimeSpan PostponeDelay => TimeSpan.FromMinutes(15);
    /// <summary>
    /// Cuánto espera lo de una organización cuyos datos no responden (E10-H, K1) antes de volver a probar: nadie avisa cuándo vuelven.
    /// </summary>
    TimeSpan DataUnavailableDelay => TimeSpan.FromMinutes(1);
}
