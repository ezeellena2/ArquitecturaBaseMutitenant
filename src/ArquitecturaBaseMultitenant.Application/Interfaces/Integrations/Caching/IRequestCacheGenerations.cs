namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;

/// <summary>Permite releer generaciones vigentes dentro de un pedido que queda abierto.</summary>
public interface IRequestCacheGenerations
{
    void RefreshOnNextRead();

    /// <summary>Agrupa los controles de un worker únicamente durante una decisión de acceso.</summary>
    IDisposable? BeginAuthorization(Guid userId, Guid? tenantId);
}
