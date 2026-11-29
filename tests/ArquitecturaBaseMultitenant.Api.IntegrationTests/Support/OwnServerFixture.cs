namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Fixture de clase con <see cref="ApiFactory.WithOwnServer"/>: un PostgreSQL propio para las pruebas que cambian roles del
/// servidor o corren el bootstrap sobre otra base. Las demás usan <see cref="ApiFactory"/>, con su copia de la plantilla
/// del servidor compartido.
/// </summary>
public sealed class OwnServerFixture : IAsyncLifetime
{
    public ApiFactory Factory { get; } = ApiFactory.WithOwnServer();

    public ValueTask InitializeAsync() => Factory.InitializeAsync();

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}
