namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Pruebas que miden la memoria administrada en uso de todo el proceso (<see cref="LiveMemoryPeak"/>): corren solas, sin otras
/// colecciones en paralelo, para no contar lo que tienen en uso otras pruebas.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IsolatedMemoryTestGroup
{
    public const string Name = "Isolated Memory";
}
