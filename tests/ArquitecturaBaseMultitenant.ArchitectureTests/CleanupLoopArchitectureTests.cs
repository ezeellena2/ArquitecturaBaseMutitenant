using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-711: un trabajo de fondo que borra o avisa por lotes no se queda hasta vaciar: su bucle lo maneja <c>CleanupDrain</c>,
/// que corta por tiempo y reparte entre colas.
/// </summary>
public sealed class CleanupLoopArchitectureTests
{
    [Fact]
    public void Background_jobs_do_not_loop_until_empty_on_their_own() =>
        Assert.Empty(FilesWithLine(IsLoop));

    /// <summary>Con una pasada por día, lo que no entró espera hasta mañana: el resultado de la limpieza dice si quedó algo, y va al registro.</summary>
    [Fact]
    public void Background_jobs_do_not_hide_that_they_ran_out_of_time() =>
        Assert.Empty(FilesWithLine(line => line.StartsWith("await CleanupDrain.", StringComparison.Ordinal)));

    // No limpian por lotes: uno lee hasta el final una sola búsqueda paginada de Jira y el otro copia los bytes de un archivo.
    private static readonly HashSet<string> ReadToTheEnd = ["HelpdeskReconcileService", "LocalFileStore"];

    /// <summary>El bucle tampoco puede quedar un paso más adentro, en el servicio que recibe el trabajo por reloj.</summary>
    [Fact]
    public void What_a_background_job_calls_does_not_loop_until_empty_either()
    {
        var infrastructure = typeof(Infrastructure.DependencyInjection).Assembly;
        Type[] types = [.. infrastructure.GetTypes(), .. typeof(Application.DependencyInjection).Assembly.GetTypes()];
        var called = infrastructure.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IScheduledJob)))
            .SelectMany(job => job.GetConstructors()).SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType).Where(type => type.IsInterface).ToHashSet();
        var names = types.Where(type => type is { IsClass: true, IsAbstract: false } && type.GetInterfaces().Any(called.Contains))
            .Select(type => type.Name).Where(name => !ReadToTheEnd.Contains(name)).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("HelpdeskIncidentAutomationRunner", names);

        var looping = Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => names.Contains(Path.GetFileName(path).Split('.')[0]))
            .Where(path => File.ReadLines(path).Any(line => IsLoop(line.TrimStart()))).Select(Path.GetFileName);
        Assert.Empty(looping);
    }

    private static bool IsLoop(string line) => line.StartsWith("while (", StringComparison.Ordinal) || line is "do" or "do {";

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
