using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantOperationsReader
{
    Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct);
    /// <summary>Solo para el adaptador de transcripción con identidad de ejecución; nunca exponer por HTTP.</summary>
    Task<string?> ReadSpeechKeyAsync(CancellationToken ct);
    /// <summary>Hay una clave guardada que esta copia no puede descifrar. Lo mira la pantalla de Plataforma.</summary>
    Task<bool> IsSpeechKeyUnreadableAsync(CancellationToken ct);
    void Invalidate();
}
