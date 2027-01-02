using ArquitecturaBaseMultitenant.Api;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-687: la herencia propia tiene como mucho <see cref="MaxDepth"/> niveles y las clases base son una lista cerrada con
/// su motivo (<c>BaseClasses.txt</c>), que solo baja. Lo que se comparte va por composición. La profundidad cuenta solo
/// clases de <c>src/</c>: las del framework (ControllerBase, DbContext) no suman.
/// </summary>
public sealed class InheritanceTests
{
    private const string FileName = "BaseClasses.txt";
    private const int MaxDepth = 2;
    // Excepción de E4 (02/01/2027): tres más, las de las tablas mellizas de propuestas y reportes de Plataforma y sus rutas.
    private const int BaseClassCeiling = 59;

    private static readonly Type[] SourceTypes =
    [
        .. new[] { typeof(Entity), typeof(PagedRequest), typeof(ApplicationDbContext), typeof(DependencyInjection) }
            .SelectMany(type => type.Assembly.GetTypes())
            .Where(type => type.IsClass && !(type.IsAbstract && type.IsSealed)
                && type.Namespace?.StartsWith("ArquitecturaBaseMultitenant.", StringComparison.Ordinal) == true),
    ];

    [Fact]
    public void Base_classes_are_a_closed_list_with_a_reason()
    {
        var listed = Listed();
        var found = BaseClasses(SourceTypes).ToHashSet(StringComparer.Ordinal);

        string[] unlisted = [.. found.Except(listed.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Assert.True(unlisted.Length == 0,
            $"Clases base nuevas (preferí composición, o sumalas a {FileName} con su motivo):{Environment.NewLine}{string.Join(Environment.NewLine, unlisted)}");
        Assert.Empty(listed.Keys.Except(found, StringComparer.Ordinal));
        Assert.All(listed.Values, why => Assert.False(string.IsNullOrWhiteSpace(why)));
        Assert.True(listed.Count == BaseClassCeiling, $"El tope de {FileName} es {BaseClassCeiling} y hay {listed.Count}: solo baja.");
    }

    [Fact]
    public void Own_inheritance_is_shallow() =>
        Assert.Empty(SourceTypes.Where(type => Depth(type, SourceTypes) > MaxDepth).Select(type => type.FullName));

    [Fact]
    public void The_control_counts_own_levels_and_sees_a_base_class()
    {
        Type[] probes = [typeof(ProbeRoot), typeof(ProbeMiddle), typeof(ProbeLeaf), typeof(ProbeDeep)];

        Assert.Equal(3, Depth(typeof(ProbeDeep), probes));
        Assert.Equal(0, Depth(typeof(ProbeRoot), probes));
        Assert.Equal([Name(typeof(ProbeLeaf)), Name(typeof(ProbeMiddle)), Name(typeof(ProbeRoot))],
            BaseClasses(probes).Order(StringComparer.Ordinal));
    }

    // Base es la abstracta o la que otra clase propia extiende.
    private static IEnumerable<string> BaseClasses(Type[] types) =>
        types.Where(type => type.IsAbstract).Concat(types.SelectMany(type => Ancestors(type, types)))
            .Select(Name).Distinct(StringComparer.Ordinal);

    private static int Depth(Type type, Type[] types) => Ancestors(type, types).Count();

    private static IEnumerable<Type> Ancestors(Type type, Type[] types)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var definition = current.IsGenericType ? current.GetGenericTypeDefinition() : current;
            if (types.Contains(definition)) yield return definition;
        }
    }

    private static string Name(Type type) => type.FullName!["ArquitecturaBaseMultitenant.".Length..];

    private static Dictionary<string, string> Listed() =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", FileName))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('|', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(fields => fields[0], fields => fields.Length > 1 ? fields[1] : "", StringComparer.Ordinal);

#pragma warning disable CA1812, CA1852 // Solo se miran con reflexión.
    private class ProbeRoot;

    private class ProbeMiddle : ProbeRoot;

    private class ProbeLeaf : ProbeMiddle;

    private sealed class ProbeDeep : ProbeLeaf;
#pragma warning restore CA1812, CA1852
}
