namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Las clases que levantan la Api en Development o corren el bootstrap sobre su base. El bootstrap cambia los roles del
/// PostgreSQL compartido (<c>ALTER ROLE</c>), y dos a la vez chocan («tuple concurrently updated»): por eso corren juntas, en
/// serie, con su propia <see cref="ApiFactory"/>, y no entran en el reparto de <see cref="ApiTestCollectionFactory"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class DevelopmentHostTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api Development";
}
