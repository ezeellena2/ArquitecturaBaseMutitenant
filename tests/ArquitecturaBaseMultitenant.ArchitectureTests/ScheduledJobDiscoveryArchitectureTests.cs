using System.Resources;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0077 §2 y <c>docs/rules/trabajos-de-fondo.md</c> (KAN-456, KAN-459): ningún <see cref="IScheduledJob"/> recorre
/// <c>platform.Tenants</c> a ciegas con <see cref="TenantJobRunner.RunBusinessesAsync"/>,
/// <see cref="TenantJobRunner.RunActiveBusinessesAsync"/> ni listando todas las organizaciones por <c>ITenantReader</c>.
/// Primero descubre los <c>TenantId</c> con filas vencidas y llama a <see cref="TenantJobRunner.RunAsync"/>.
/// </summary>
public sealed class ScheduledJobDiscoveryArchitectureTests
{
    private static readonly string TenantJobRunnerType = typeof(TenantJobRunner).FullName!;
    private const string TenantReaderInterface = "ArquitecturaBaseMultitenant.Application.Interfaces.Persistence.ITenantReader";
    private const string TenantReaderType = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers.TenantReader";

    [Fact]
    public void Scheduled_jobs_never_scan_all_businesses_without_prior_discovery()
    {
        var infrastructure = typeof(IScheduledJob).Assembly;
        var api = Assembly.Load("ArquitecturaBaseMultitenant.Api");

        var scheduledJobs = new[] { infrastructure, api }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IScheduledJob).IsAssignableFrom(type))
            .ToArray();

        Assert.NotEmpty(scheduledJobs);

        var violations = new List<string>();
        foreach (var group in scheduledJobs.GroupBy(type => type.Assembly))
        {
            var entryMethods = group
                .Select(type => type.GetMethod(
                    nameof(IScheduledJob.RunAsync),
                    BindingFlags.Public | BindingFlags.Instance,
                    [typeof(CancellationToken)])!)
                .ToArray();

            var reachability = MethodCallReachability.MaxTargetCallsPerExecution(
                group.Key,
                entryMethods,
                IsBlindTenantScanCall);

            foreach (var (method, count) in reachability)
            {
                if (count > 0)
                {
                    violations.Add($"{method.DeclaringType?.FullName}.{method.Name}");
                }
            }
        }

        // Tampoco ningún otro tipo fuera de TenantJobRunner invoca RunBusinessesAsync o RunActiveBusinessesAsync.
        var directCalls = new[] { infrastructure, api }
            .SelectMany(CallSites.Calls)
            .Where(call => call.Owner != TenantJobRunnerType && IsBlindTenantScanCall(call.DeclaringType, call.Method))
            .Select(call => $"{call.Owner}.{call.OwnerMethod} -> {call.DeclaringType}.{call.Method}");

        violations.AddRange(directCalls);

        Assert.Empty(violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_catches_direct_and_helper_calls_to_blind_tenant_scans_and_accepts_discovered_ids()
    {
        var direct = typeof(BlindDirectScheduledJobFixture).GetMethod(nameof(IScheduledJob.RunAsync))!;
        var indirect = typeof(BlindIndirectScheduledJobFixture).GetMethod(nameof(IScheduledJob.RunAsync))!;
        var discovered = typeof(DiscoveredScheduledJobFixture).GetMethod(nameof(IScheduledJob.RunAsync))!;

        var reachability = MethodCallReachability.MaxTargetCallsPerExecution(
            typeof(ScheduledJobDiscoveryArchitectureTests).Assembly,
            [direct, indirect, discovered],
            IsBlindTenantScanCall);

        Assert.True(reachability[direct] >= 1);
        Assert.True(reachability[indirect] >= 1);
        Assert.Equal(0, reachability[discovered]);
    }

    private static bool IsBlindTenantScanCall(string declaringType, string methodName) =>
        (declaringType == TenantJobRunnerType
            && methodName is nameof(TenantJobRunner.RunBusinessesAsync) or nameof(TenantJobRunner.RunActiveBusinessesAsync))
        || (declaringType is TenantReaderInterface or TenantReaderType
            && methodName is "ListBusinessesAsync" or "ListActiveBusinessesAsync");

    private sealed class BlindDirectScheduledJobFixture(TenantJobRunner runner) : IScheduledJob
    {
        public static string Id => "fixture.blind-direct";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 * * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            await runner.RunBusinessesAsync((_, _) => Task.CompletedTask, cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }

    private sealed class BlindIndirectScheduledJobFixture(TenantJobRunner runner) : IScheduledJob
    {
        public static string Id => "fixture.blind-indirect";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 * * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            await ScanThroughHelperAsync(cancellationToken);
            return new(JobRunOutcome.Completed);
        }

        private Task ScanThroughHelperAsync(CancellationToken cancellationToken) =>
            runner.RunActiveBusinessesAsync((_, _) => Task.CompletedTask, cancellationToken);
    }

    private sealed class DiscoveredScheduledJobFixture(TenantJobRunner runner) : IScheduledJob
    {
        public static string Id => "fixture.discovered";

        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 * * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            Guid[] discoveredTenantIds = [];
            await runner.RunAsync(discoveredTenantIds, (_, _) => Task.CompletedTask, cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }
}
