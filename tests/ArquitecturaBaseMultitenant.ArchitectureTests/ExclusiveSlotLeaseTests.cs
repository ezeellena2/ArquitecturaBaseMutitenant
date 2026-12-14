namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-678: un lugar de <c>IExclusiveSlots</c> se renueva solo mientras se tiene, pero puede perderse (Redis caído más que el
/// vencimiento, una pausa larga de la copia). Quien lo toma ata <c>LeaseLost</c> al token de su trabajo, así no sigue a la
/// par de otra copia que ya lo tomó. Cada archivo de <c>src/</c> que usa <c>IExclusiveSlots</c> nombra <c>LeaseLost</c>, salvo
/// los de la lista, con su motivo.
/// </summary>
public sealed class ExclusiveSlotLeaseTests
{
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Security/IExclusiveSlots.cs"] = "declara el puerto.",
        ["ArquitecturaBaseMultitenant.Infrastructure/Caching/CachingRegistration.cs"] = "solo lo registra.",
        ["ArquitecturaBaseMultitenant.Infrastructure/Caching/LocalExclusiveSlots.cs"] = "lo implementa en la copia.",
        ["ArquitecturaBaseMultitenant.Infrastructure/Caching/RedisExclusiveSlots.cs"] = "lo implementa y señala la pérdida.",
        ["ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormPublicationChannelGuard.cs"] =
            "devuelve el lugar a FormPublicationService.ResolveAsync, que ata LeaseLost.",
        ["ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppTemplateSyncJob.cs"] =
            "lo usa a través de ExclusiveCycle, que ata LeaseLost.",
    };

    [Fact]
    public void Every_exclusive_slot_holder_cuts_its_work_when_the_slot_is_lost()
    {
        var root = Path.Combine(SolutionRoot.FullPath, "src");
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(file => (Path: Path.GetRelativePath(root, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .ToList();

        Assert.Empty(Offenders(files));
        Assert.DoesNotContain(Allowed.Keys, path => files.All(file => file.Path != path));
    }

    [Fact]
    public void Detector_rejects_a_holder_that_ignores_the_lost_slot()
    {
        const string Holder = """
            internal sealed class Sweeper(IExclusiveSlots slots)
            {
                public async Task RunAsync(CancellationToken ct)
                {
                    await using var slot = await slots.TryTakeAsync("sweep", Guid.Empty, ct);
                    await SweepAsync(ct);
                }
            }
            """;

        Assert.Equal(new[] { "Sweeper.cs" }, Offenders([("Sweeper.cs", Holder)]));
        Assert.Empty(Offenders([("Sweeper.cs", Holder.Replace("SweepAsync(ct)", "SweepAsync(slot!.LeaseLost)", StringComparison.Ordinal))]));
    }

    private static List<string> Offenders(IEnumerable<(string Path, string Text)> files) =>
        [.. files
            .Where(file => file.Text.Contains("IExclusiveSlots", StringComparison.Ordinal)
                && !file.Text.Contains("LeaseLost", StringComparison.Ordinal)
                && !Allowed.ContainsKey(file.Path))
            .Select(file => file.Path)];
}
