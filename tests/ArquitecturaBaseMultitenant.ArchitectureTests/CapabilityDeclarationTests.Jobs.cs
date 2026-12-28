using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>TR-04. El catálogo del operador no admite datos de personas ni canales excluidos.</summary>
public sealed partial class CapabilityDeclarationTests
{
    [Fact]
    public void Job_reads_cover_exactly_the_operator_routes_without_people_or_excluded_channels()
    {
        var rows = File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests",
                "CapabilityCoverage", "jobs.tsv"))
            .Where(line => line.Length > 0 && !line.StartsWith('#')).Select(line => line.Split('\t')).ToArray();
        var reads = DeclaredReads().Where(r => r.Routes.Any(IsJobRoute) || rows.Any(row => row[1] == r.Key)).ToArray();
        Assert.Equal(rows.Select(row => row[0]).Distinct().Order(), reads.SelectMany(r => r.Routes).Order());
        foreach (var row in rows)
        {
            var read = Assert.Single(reads, r => r.Key == row[1] && r.Routes.Contains(row[0]));
            Assert.True(IsSafeJobRead(read));
            if (row[2] == "-") continue;
            Assert.False(string.IsNullOrWhiteSpace(row[3]) || row[3] == "-");
            Assert.False(ConflictingChannel(read, row[2]));
        }
        Assert.All(DeclaredDatasets().Where(d => d.Key == "job_runs"), d =>
        {
            Assert.Equal(Access.Platform, d.Access);
            Assert.Equal(CapabilityExposureKind.PlatformWithoutPeople, d.Exposure.Kind);
            Assert.Null(d.SubjectDimension);
        });
    }

    [Fact]
    public void Job_rules_reject_people_and_an_exclusion_for_an_enabled_channel()
    {
        var read = DeclaredReads().Single(r => r.Key == "platform_jobs");
        Assert.False(IsSafeJobRead(read with { Exposure = CapabilityExposure.Platform }));
        Assert.False(IsSafeJobRead(read with { Access = Access.Business }));
        Assert.True(ConflictingChannel(read, nameof(CapabilityChannel.Assistant)));
    }

    private static bool ConflictingChannel(ReadCapability read, string excluded) =>
        read.Exposure.Allows(Enum.Parse<CapabilityChannel>(excluded), read.Access);

    private static bool IsJobRoute(string route) =>
        route.StartsWith("GET api/platform/scheduled-jobs", StringComparison.Ordinal)
        || route.StartsWith("GET api/platform/stuck-work", StringComparison.Ordinal);

    private static bool IsSafeJobRead(ReadCapability read) =>
        read.Access == Access.Platform && read.Exposure.Kind == CapabilityExposureKind.PlatformWithoutPeople
        && read.Permissions.SequenceEqual([PlatformPermissions.Jobs.Read]) && read.Module is null;
}
