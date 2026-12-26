namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Pruebas que miden el pico de memoria administrada del proceso (<see cref="GC.GetTotalMemory"/>): corren solas, sin otras
/// colecciones en paralelo, para que el heap no mezcle asignaciones de otros tests del mismo proceso.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IsolatedMemoryTestGroup
{
    public const string Name = "Isolated Memory";
}
