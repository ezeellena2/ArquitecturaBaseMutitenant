using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Common;

/// <summary>
/// <see cref="StoredInstant"/>: la única forma de cortar un instante a la precisión de <c>timestamptz</c>, que comparten dar de baja un
/// formulario, la reautenticación y la invitación de un operador.
/// </summary>
public sealed class StoredInstantTests
{
    [Fact]
    public void Truncate_drops_the_ticks_below_a_microsecond_and_keeps_the_kind()
    {
        var value = new DateTime(2026, 12, 7, 3, 4, 5, DateTimeKind.Utc).AddTicks(1_234_567);

        var stored = StoredInstant.Truncate(value);

        Assert.Equal(new DateTime(2026, 12, 7, 3, 4, 5, DateTimeKind.Utc).AddTicks(1_234_560), stored);
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(stored, StoredInstant.Truncate(stored));
    }

    [Fact]
    public void Nobody_else_cuts_an_instant_to_microseconds_by_hand()
    {
        // Si cambia la precisión que guarda la base, se cambia en un solo lugar.
        var root = SolutionRoot();
        var copies = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.EndsWith($"{Path.DirectorySeparatorChar}StoredInstant.cs", StringComparison.Ordinal)
                && File.ReadAllText(path).Contains("% TimeSpan.TicksPerMicrosecond", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        Assert.Empty(copies);
    }

    private static string SolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The solution root was not found.");
    }
}
