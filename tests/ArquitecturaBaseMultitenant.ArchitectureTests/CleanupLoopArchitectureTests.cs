
namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-711: un trabajo de fondo que borra o avisa por lotes no se queda hasta vaciar: su bucle lo maneja <c>CleanupDrain</c>,
/// que corta por tiempo y reparte entre colas.
/// </summary>
public sealed class CleanupLoopArchitectureTests
{
    [Fact]
    public void Background_jobs_do_not_loop_until_empty_on_their_own() =>
        Assert.Empty(FilesWithLine(line => line.StartsWith("while (", StringComparison.Ordinal) || line is "do" or "do {"));

    /// <summary>Con una pasada por día, lo que no entró espera hasta mañana: el resultado de la limpieza dice si quedó algo, y va al registro.</summary>
    [Fact]
    public void Background_jobs_do_not_hide_that_they_ran_out_of_time() =>
        Assert.Empty(FilesWithLine(line => line.StartsWith("await CleanupDrain.", StringComparison.Ordinal)));

    private static string?[] FilesWithLine(Func<string, bool> forbidden)
    {
        var sources = Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Infrastructure"),
                "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is var name
                && (name.EndsWith("Job.cs", StringComparison.Ordinal)
                    || name.EndsWith("SafetyNetParticipant.cs", StringComparison.Ordinal)))
            .ToArray();

        Assert.NotEmpty(sources);
        return [.. sources.Where(path => File.ReadLines(path).Any(line => forbidden(line.TrimStart()))).Select(Path.GetFileName)];
    }
}
