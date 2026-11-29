namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Base, carpeta de archivos y host propios, sin trabajos de fondo (<see cref="ApiFactory.BackgroundJobs"/> apagado), para
/// las pruebas que corren a mano un trabajo que barre toda la base o toda la carpeta: la limpieza de idempotencia y la
/// retención del Asistente. Con la <see cref="ApiFactory"/> compartida, el mismo trabajo prendido de fondo con el reloj
/// real compite con la prueba en el medio de sus pasos (KAN-275).
/// </summary>
public sealed class ManualJobsFixture : IAsyncLifetime
{
    public ApiFactory Factory { get; } = new() { BackgroundJobs = false };

    public ValueTask InitializeAsync() => Factory.InitializeAsync();

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}

/// <summary>Las clases que corren a mano un trabajo de fondo comparten una <see cref="ManualJobsFixture"/> y van de a una.</summary>
[CollectionDefinition(Name)]
public sealed class ManualJobsGroup : ICollectionFixture<ManualJobsFixture>
{
    public const string Name = "ManualJobs";
}
