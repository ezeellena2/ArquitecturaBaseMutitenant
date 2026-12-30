using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Las reglas del PostgreSQL compartido (<see cref="SharedPostgres"/>, docs/rules/tests.md), leídas del código de las pruebas:
/// cada <see cref="ApiFactory"/> tiene su copia de la base con otro nombre, así que ninguna prueba nombra <c>appdb</c> (usa
/// <c>factory.DatabaseName</c>), y lo que lee de <c>pg_locks</c> o <c>pg_stat_activity</c> lo filtra por su base, porque esas
/// vistas muestran las de todas las fábricas que corren a la vez. Solo nombran <c>appdb</c> las piezas con un servidor propio.
/// </summary>
public sealed partial class SharedPostgresRulesTests
{
    private static readonly string[] OwnServer =
    [
        "Support/ApiFactory.cs",
        "Support/IsolatedDatabaseConnections.cs",
        "Persistence/BootstrapTests.cs",
        "Identity/DevelopmentSeedTests.cs",
        "Identity/ConcurrentDevelopmentSeedTests.cs",
        "Identity/ProductionSeedTests.cs",
    ];

    [Fact]
    public void No_test_names_the_appdb_database_of_a_shared_server()
    {
        var offenders = Sources()
            .Where(source => !OwnServer.Contains(source.Path, StringComparer.Ordinal) && AppDbName().IsMatch(source.Text))
            .Select(source => source.Path);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Server_wide_views_are_filtered_by_the_test_database()
    {
        var offenders = Sources()
            .Where(source =>
                (source.Text.Contains("FROM pg_locks", StringComparison.Ordinal)
                    && !source.Text.Contains("datname = current_database()", StringComparison.Ordinal))
                || (source.Text.Contains("FROM pg_stat_activity", StringComparison.Ordinal)
                    && !source.Text.Contains("datname = @database", StringComparison.Ordinal)
                    && !source.Text.Contains("pg_blocking_pids(", StringComparison.Ordinal)))
            .Select(source => source.Path);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Only_publication_worker_tests_may_discover_other_ready_publications()
    {
        var offenders = Sources()
            .Where(source => SweepsPublications(source.Path, source.Text))
            .Select(source => source.Path);

        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("await FormPublicationsTests.RunWorkerIterationAsync(services);", true)]
    [InlineData("Task Forward() => FormPublicationsTests.\n    RunWorkerIterationAsync(services);", true)]
    [InlineData("Func<IServiceProvider, Task> drain = FormPublicationsTests.RunWorkerIterationAsync;", true)]
    [InlineData("var ready = repository.ReadyWorks(now, now);", true)]
    [InlineData("var discover = repository\n    .ReadyWorks;", true)]
    [InlineData("await otherWorker.RunWorkerIterationAsync(services);", false)]
    [InlineData("const string label = \"ReadyWorks\";", false)]
    [InlineData("await runner.RunAsync(publicationId, Ct);", false)]
    [InlineData("await repository.FindReadyAsync(publicationId, now, Ct);", false)]
    public void Publication_isolation_covers_forwarders_and_preserves_the_worker_fixture(string source, bool sweeps)
    {
        Assert.Equal(sweeps, SweepsPublications("Support/PublicationHelper.cs", source));
        Assert.False(SweepsPublications("Modules/Forms/FormPublicationsTests.cs", source));
    }

    private static bool SweepsPublications(string path, string source) =>
        path != "Modules/Forms/FormPublicationsTests.cs" && PublicationSweep().IsMatch(source);

    [GeneratedRegex(@"\bFormPublicationsTests\s*\.\s*RunWorkerIterationAsync\b|\.\s*ReadyWorks\b")]
    private static partial Regex PublicationSweep();

    private static IEnumerable<(string Path, string Text)> Sources()
    {
        var project = Path.Combine(RepositoryRoot(), "tests", "ArquitecturaBaseMultitenant.Api.IntegrationTests");
        return Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Select(file => (Path: Path.GetRelativePath(project, file).Replace('\\', '/'), File: file))
            .Where(item => !item.Path.StartsWith("bin/", StringComparison.Ordinal)
                && !item.Path.StartsWith("obj/", StringComparison.Ordinal)
                && item.Path != "Support/SharedPostgresRulesTests.cs")
            .Select(item => (item.Path, File.ReadAllText(item.File)));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [GeneratedRegex("""Database\s*=\s*"appdb"|Database=appdb""")]
    private static partial Regex AppDbName();
}
