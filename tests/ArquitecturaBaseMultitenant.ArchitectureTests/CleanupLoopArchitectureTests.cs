
namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-711: un trabajo de fondo que borra o avisa por lotes no se queda hasta vaciar: su bucle lo maneja <c>CleanupDrain</c>,
/// que corta por tiempo y reparte entre colas. Un bucle propio se declara acá con su tope.
/// </summary>
public sealed class CleanupLoopArchitectureTests
{
    private static readonly Dictionary<string, string> OwnLimits = new(StringComparer.Ordinal)
    {
        ["StoredFileSafetyNetJob.cs"] = "StoredFileCleanupPolicy.MaxPagesPerRun",
        ["FormDocumentRetentionJob.cs"] = "su propio presupuesto de tiempo",
    };

    [Fact]
    public void Background_jobs_do_not_loop_until_empty_on_their_own()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Infrastructure"),
                "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is var name
                && (name.EndsWith("Job.cs", StringComparison.Ordinal)
                    || name.EndsWith("SafetyNetParticipant.cs", StringComparison.Ordinal)))
            .ToArray();

        Assert.NotEmpty(sources);
        Assert.Empty(sources
            .Where(path => !OwnLimits.ContainsKey(Path.GetFileName(path)))
            .Where(path => File.ReadLines(path).Select(line => line.TrimStart())
                .Any(line => line.StartsWith("while (", StringComparison.Ordinal) || line is "do" or "do {"))
            .Select(Path.GetFileName));
    }

}
