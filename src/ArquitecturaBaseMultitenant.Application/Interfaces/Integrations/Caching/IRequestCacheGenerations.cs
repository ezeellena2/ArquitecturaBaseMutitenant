namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;

/// <summary>Permite releer generaciones vigentes dentro de un pedido que queda abierto.</summary>
public interface IRequestCacheGenerations
{
    void RefreshOnNextRead();
}
