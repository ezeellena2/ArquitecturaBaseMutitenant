using System.Reflection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// B14 (KAN-419 a KAN-421, trabajos-de-fondo): ningún trabajo por minuto entra a cada organización sin una consulta previa. La
/// pre-consulta de un puerto (<c>FindDue…</c> o <c>…WithDue…</c>) no tiene cuerpo por defecto en la interfaz: uno que devolviera
/// todas las organizaciones (o Plataforma siempre) haría que un lector nuevo que no la responde volviera en silencio al barrido.
/// </summary>
public sealed class MinuteJobDiscoveryPortTests
{
    private static readonly Assembly ApplicationAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Application");

    [Fact]
    public void Due_discovery_methods_of_ports_have_no_default_sweep()
    {
        var discoveries = ApplicationAssembly.GetTypes()
            .Where(type => type.IsInterface)
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(IsDueDiscovery)
            .ToArray();

        Assert.NotEmpty(discoveries);
        Assert.Empty(discoveries
            .Where(method => !method.IsAbstract)
            .Select(method => $"{method.DeclaringType!.FullName}.{method.Name}"));
    }

    [Fact]
    public void Detector_recognizes_the_discovery_names_and_flags_a_default_body()
    {
        var withDefault = typeof(IProbeWithDefault).GetMethod(nameof(IProbeWithDefault.ListOrganizationIdsWithDueProbesAsync))!;
        var abstractOne = typeof(IProbeAbstract).GetMethod(nameof(IProbeAbstract.FindDueProbeTargetsAsync))!;

        Assert.True(IsDueDiscovery(withDefault));
        Assert.False(withDefault.IsAbstract);
        Assert.True(IsDueDiscovery(abstractOne));
        Assert.True(abstractOne.IsAbstract);
        Assert.False(IsDueDiscovery(typeof(IProbeAbstract).GetMethod(nameof(IProbeAbstract.ListOrganizationIdsAsync))!));
    }

    private static bool IsDueDiscovery(MethodInfo method) =>
        method.Name.StartsWith("FindDue", StringComparison.Ordinal) || method.Name.Contains("WithDue", StringComparison.Ordinal);

#pragma warning disable CA1812 // Signature-only test probes.
    private interface IProbeWithDefault
    {
        Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueProbesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private interface IProbeAbstract
    {
        Task<IReadOnlyList<Guid>> FindDueProbeTargetsAsync(CancellationToken ct);

        Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct);
    }
#pragma warning restore CA1812
}
