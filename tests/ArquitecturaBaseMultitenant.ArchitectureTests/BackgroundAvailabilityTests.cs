using System.Resources;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Que ningún trabajo de fondo nuevo se saltee el mantenimiento de una organización (H07 de E10-H, ADR 0081). La compuerta va a ir una sola
/// vez, en <see cref="TenantJobRunner"/>, que entra a cada organización con su id y corre también cada mensaje: el que pasa por ahí está
/// cubierto y no declara nada. El que llega por afuera a una tabla de las organizaciones (las ubica <c>inventario.md</c>) atiende a varias
/// juntas, y dice en <c>BackgroundAvailability.txt</c> cómo espera a la que está en pausa.
/// <para>
/// El recorrido sobreaproxima y no ve qué hace una función de la base: descubrir con una quién tiene trabajo no cuenta.
/// </para>
/// </summary>
public sealed class BackgroundAvailabilityTests
{
    private const string ListFile = "BackgroundAvailability.txt";
    private const string Waits = "espera";
    private const string Pending = "H07";
    private const string Apparent = "aparente";

    // Lo que arranca sin un mensaje: los trabajos por reloj y los rescates al arrancar. El último es interno de Infrastructure.
    private static readonly Type[] Contracts =
    [
        typeof(IScheduledJob),
        typeof(IBackgroundSafetyNetParticipant),
        typeof(TenantJobRunner).Assembly.GetType("ArquitecturaBaseMultitenant.Infrastructure.Queues.ILocalDispatchRecovery", throwOnError: true)!,
    ];

    [Fact]
    public void Work_that_serves_several_organizations_at_once_says_how_it_waits_for_a_paused_one()
    {
        var api = Assembly.Load("ArquitecturaBaseMultitenant.Api");
        using var graph = StorageLocationTests.ProductionGraph(api);
        var jobs = WithoutOrganization([.. typeof(TenantJobRunner).Assembly.GetTypes(), .. api.GetTypes()], BackgroundWork.Catalog(), graph.Code);

        // Que vea los trabajos de hoy, de las tres clases: si dejara de leerlos, pasaría callado.
        string[] today = ["messaging.drain-outbox", "messaging.outbox-retention", "OutboxSafetyNetParticipant"];
        Assert.Empty(today.Except(jobs.Select(job => job.Name), StringComparer.Ordinal));

        // En quien confirma están juntas las filas de todas (envíos, claves, turnos del Asistente), menos las generaciones de caché: cada base
        // lleva las suyas y casi todo las lee.
        var tables = StorageLocationTests.TablesIn(StorageLocationTests.Operational, StorageLocationTests.WithTheCommit)
            .Where(table => table != "platform.CacheTagVersions").ToHashSet(StringComparer.Ordinal);
        var listed = File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", ListFile))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries) is [var job, (Waits or Pending or Apparent) and var state, { Length: > 0 }]
                ? (job, state)
                : throw new FormatException($"{ListFile}: «{line}» no dice trabajo | {Waits}, {Pending} o {Apparent} | motivo."))
            .ToDictionary(StringComparer.Ordinal);

        var issues = Issues(ServingSeveral(jobs, tables, graph), listed);
        Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void The_control_flags_work_outside_the_runner_and_asks_nothing_from_the_work_inside()
    {
        var probes = typeof(BackgroundAvailabilityTests).GetNestedTypes(BindingFlags.NonPublic);
        using var graph = new StorageGraph(probes, [typeof(BackgroundAvailabilityTests).Assembly],
            new Dictionary<Type, string> { [typeof(ProbeOrder)] = "tenant.Pedidos" });
        QueuedMessageDefinition[] messages =
        [
            QueuedMessageDefinition.For<ProbeOwn>("probe.own", []),
            QueuedMessageDefinition.For<ProbeShared>("probe.shared", []),
            QueuedMessageDefinition.For<ProbeWaiting>("probe.waiting", [], runsAsPlatform: true),
        ];

        // Ni el mensaje con su organización ni el trabajo de adentro.
        var serving = ServingSeveral(WithoutOrganization(probes, messages, graph.Code), ["tenant.Pedidos"], graph);
        Assert.Equal(["ProbeRescue", "probe.outside", "probe.shared", "probe.waiting"], serving.Keys.Order(StringComparer.Ordinal));

        var issues = Issues(serving, new Dictionary<string, string>
        {
            ["ProbeRescue"] = Waits,
            ["probe.old"] = Pending,
            ["probe.shared"] = Pending,
            ["probe.waiting"] = Waits,
        });
        Assert.Collection(issues,
            issue => Assert.StartsWith("probe.outside atiende a varias organizaciones por afuera de TenantJobRunner (tenant.Pedidos, en ProbeOrders.PurgeAsync)", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("probe.old ya no", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("ProbeRescue dice «espera»", issue, StringComparison.Ordinal));
    }

    // Un mensaje con su organización corre con ella por el ejecutor: está cubierto y no se mira más.
    private static (string Name, MethodDefinition[] Entries)[] WithoutOrganization(IEnumerable<Type> types,
        IEnumerable<QueuedMessageDefinition> messages, ExternalWaitGraph code) =>
    [
        .. messages.Where(message => message.RunsAsPlatform || BackgroundWork.IsSentWithoutTenant(message.MessageType, code))
            .Select(message => (message.Identity, BackgroundWork.ConsumerMethods(message.MessageType, code))),
        .. types.Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces().Where(contract => Contracts.Contains(contract)),
                (type, contract) => (type.GetProperty(nameof(IScheduledJob.Id))?.GetValue(null) as string ?? type.Name,
                    new[] { code.Definition(type).Methods.Single(method => Implements(method, contract)) })),
    ];

    private static bool Implements(MethodDefinition method, Type contract) => !method.IsStatic
        && contract.GetMethod(method.Name)?.GetParameters().Length == method.Parameters.Count;

    // Los que llegan a una de las tablas: cuál y dónde, la primera que encuentran, y si le preguntan a ITenantAvailability.
    private static Dictionary<string, (string Use, bool Waits)> ServingSeveral(IEnumerable<(string Name, MethodDefinition[] Entries)> jobs,
        HashSet<string> tables, StorageGraph graph)
    {
        // No se sigue lo que el ejecutor corre con una organización. Tampoco dejar un envío: va a la base que guarda y lo atiende el drenaje.
        var withTenant = BackgroundWork.RunWithATenant(graph.Code);
        bool Skips(Instruction instruction) => instruction.Operand is MethodReference called
            && (called.DeclaringType.FullName == BackgroundWork.Runner
                || (called.DeclaringType.FullName == typeof(IOutbox).FullName && called.Name == nameof(IOutbox.Enqueue))
                || (instruction.OpCode.Code is Code.Ldftn or Code.Ldvirtftn && withTenant.Contains(called.Resolve())));

        var serving = new Dictionary<string, (string Use, bool Waits)>(StringComparer.Ordinal);
        foreach (var (name, entries) in jobs)
        {
            var (used, waits) = graph.Reach(entries, Skips, typeof(ITenantAvailability));
            if (used.FirstOrDefault(use => tables.Contains(use.Key)) is { Key: not null } first)
            {
                serving.Add(name, ($"{first.Key}, en {first.Value}", waits));
            }
        }

        return serving;
    }

    private static List<string> Issues(Dictionary<string, (string Use, bool Waits)> serving, Dictionary<string, string> listed) =>
    [
        .. serving.Where(job => !listed.ContainsKey(job.Key))
            .Select(job => $"{job.Key} atiende a varias organizaciones por afuera de {nameof(TenantJobRunner)} ({job.Value.Use}) y no esperaría a la "
                + "que está en mantenimiento. Dale el TenantId al mensaje o entrá a cada una con el ejecutor: la espera se resuelve ahí. "
                + $"Si las tiene que atender juntas, o no toca sus datos, sumalo a {ListFile} con el motivo."),
        .. listed.Keys.Where(job => !serving.ContainsKey(job))
            .Select(job => $"{job} ya no existe o ya no atiende a varias juntas: sacalo de {ListFile}."),
        .. listed.Where(row => row.Value == Waits && serving.TryGetValue(row.Key, out var job) && !job.Waits)
            .Select(row => $"{row.Key} dice «{Waits}» en {ListFile} y no le pregunta a {nameof(ITenantAvailability)} si la organización está en pausa."),
    ];

#pragma warning disable CA1812 // Casos de control que se leen del IL, nunca se instancian.
    private sealed class ProbeOrder;

    private sealed class ProbeDbContext(DbContextOptions options) : DbContext(options);

    private sealed class ProbeOrders(ProbeDbContext context)
    {
        public Task<int> PurgeAsync(CancellationToken ct) => context.Set<ProbeOrder>().ExecuteDeleteAsync(ct);
    }

    private sealed class ProbeInsideJob(TenantJobRunner runner) : IScheduledJob
    {
        public static string Id => "probe.inside";
        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 * * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            await runner.RunAsync([Guid.Empty], (services, ct) => services.GetRequiredService<ProbeOrders>().PurgeAsync(ct), cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }

    // Una parte va por el ejecutor y la otra no, aunque arme su delegado antes de llamarlo.
    private sealed class ProbeOutsideJob(TenantJobRunner runner, ProbeOrders orders) : IScheduledJob
    {
        public static string Id => "probe.outside";
        public static string Function => "limits";
        public static ResourceManager Texts => WorkTexts.ResourceManager;
        public static string Cron => "0 * * * *";

        public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
        {
            Func<CancellationToken, Task> all = orders.PurgeAsync;
            await runner.RunAsync([Guid.Empty], (_, _) => Task.CompletedTask, cancellationToken);
            await all(cancellationToken);
            return new(JobRunOutcome.Completed);
        }
    }

    // Usa el ejecutor, pero sin ninguna organización.
    private sealed class ProbeRescue(TenantJobRunner runner) : IBackgroundSafetyNetParticipant
    {
        public Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken) => runner.RunInScopeAsync(null,
            (services, ct) => services.GetRequiredService<ProbeOrders>().PurgeAsync(ct), cancellationToken);
    }

    private sealed record ProbeOwn(Guid? TenantId) : IQueuedMessage;
    private sealed record ProbeShared(Guid? TenantId) : IQueuedMessage;
    private sealed record ProbeWaiting(Guid? TenantId) : IQueuedMessage;

    private sealed class ProbeService(ProbeOrders orders, ITenantAvailability availability, IMessageQueue queue)
        : IQueuedMessageConsumer<ProbeShared>, IQueuedMessageConsumer<ProbeWaiting>
    {
        // Los dos que encola llevan organización, pero uno sale sin ella.
        public async Task<Result> ConsumeAsync(ProbeShared message, CancellationToken ct)
        {
            await queue.SendAsync(new ProbeOwn(message.TenantId), ct);
            await queue.SendAsync(new ProbeShared(null), ct);
            await orders.PurgeAsync(ct);
            return Result.Success();
        }

        public async Task<Result> ConsumeAsync(ProbeWaiting message, CancellationToken ct)
        {
            _ = await availability.GetAsync(Guid.Empty, ct);
            await orders.PurgeAsync(ct);
            return Result.Success();
        }
    }
#pragma warning restore CA1812
}
