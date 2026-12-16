namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>
/// Señal técnica sin estado de negocio ni datos personales para despertar lectores SSE y el monitor de un turno activo
/// (<c>ADR 0077 §1</c>, <c>KAN-455</c>). PostgreSQL sigue siendo la única fuente de verdad, autorización y privacidad.
/// </summary>
public interface IAssistantTurnNotifier
{
    Task NotifyUpdatedAsync(Guid turnId, CancellationToken cancellationToken);

    Task NotifyStopAsync(Guid turnId, CancellationToken cancellationToken);

    Task<IAssistantTurnSignalSubscription> SubscribeUpdatesAsync(Guid turnId, CancellationToken cancellationToken);

    Task<IAssistantTurnSignalSubscription> SubscribeStopAsync(Guid turnId, CancellationToken cancellationToken);
}

public interface IAssistantTurnSignalSubscription : IAsyncDisposable
{
    /// <summary>La copia lectora no tiene una suscripción remota operativa.</summary>
    bool RemoteUnavailable { get; }

    Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
