namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// El máximo de memoria administrada que sigue en uso mientras se escribe algo por partes. Cada lectura fuerza la recolección: lo que ya
/// no se usa y .NET todavía no liberó depende de la máquina, no del código que se prueba. Va en <see cref="IsolatedMemoryTestGroup"/>.
/// </summary>
internal sealed class LiveMemoryPeak
{
    private readonly long _baseline;
    private long _bytes;

    private LiveMemoryPeak(long baseline) => _baseline = baseline;

    public double Megabytes => _bytes / (1024d * 1024d);

    public static LiveMemoryPeak Start()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        return new LiveMemoryPeak(GC.GetTotalMemory(forceFullCollection: true));
    }

    public void Sample() => _bytes = Math.Max(_bytes, GC.GetTotalMemory(forceFullCollection: true) - _baseline);

    public void AssertUnder(double megabytes, string what)
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"{what}: pico de memoria viva {Megabytes:F2} MB");
        Assert.True(Megabytes < megabytes, $"{what}: el pico de memoria viva ({Megabytes:F2} MB) supera {megabytes:F0} MB.");
    }
}
