using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>El número de Plataforma que usan códigos, avisos e ingreso.</summary>
public interface IWhatsAppChannelCache
{
    /// <summary>Lee el estado vigente, esperando la carga inicial si todavía no se hizo.</summary>
    ValueTask<WhatsAppPlatformChannelRow?> GetCurrentAsync(CancellationToken ct);
    /// <summary>Lo crea desde la configuración si hace falta y lo carga, una vez por proceso.</summary>
    Task LoadAsync(CancellationToken ct);
    /// <summary>Lo relee después de un cambio confirmado, si ya está cargado; nunca escribe, así puede ir en <c>IAfterCommit</c>.</summary>
    Task RefreshAsync(CancellationToken ct);
}
