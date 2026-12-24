using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using NetArchTest.Rules;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Lo que garantiza la lectura compartida del IL: <see cref="CallSites"/> recorre cada ensamblado una sola vez por corrida
/// sin mezclar los nombres de un método con los de otro, y <see cref="GroupedTypes"/> encuentra lo mismo que NetArchTest.
/// </summary>
public sealed class CallSitesTests
{
    [Fact]
    public void An_assembly_is_read_once_and_every_rule_shares_the_result()
    {
        var assembly = typeof(CallSitesTests).Assembly;

        Assert.Same(CallSites.Calls(assembly), CallSites.Calls(assembly));
        Assert.Same(CallSites.TypeUses(assembly), CallSites.TypeUses(assembly));
        Assert.Same(CallSites.Literals(assembly), CallSites.Literals(assembly));
    }

    // Los dos métodos comparten el token de List<T>.Add: el compilador lo guarda por posición (!!0), no por nombre.
    [Fact]
    public void Each_generic_method_keeps_the_name_of_its_own_type_parameter()
    {
        var calls = CallSites.Calls(typeof(CallSitesTests).Assembly)
            .Where(call => call.Owner == typeof(CallSitesTests).FullName && call.Method == nameof(List<>.Add))
            .Select(call => (call.OwnerMethod, call.DeclaringType));

        Assert.Equal(
            [
                (nameof(AddFirst), "System.Collections.Generic.List`1<TFirst>"),
                (nameof(AddSecond), "System.Collections.Generic.List`1<TSecond>"),
            ],
            calls);
    }

    [Fact]
    public void Evaluating_by_groups_finds_the_same_types_as_the_whole_assembly()
    {
        var assembly = typeof(CallSitesTests).Assembly;
        var whole = Types.InAssembly(assembly).ShouldNot().HaveDependencyOn("Mono.Cecil").GetResult().FailingTypeNames;

        Assert.Contains(typeof(CallSites).FullName!, whole);
        Assert.Equal(whole.Order(StringComparer.Ordinal), GroupedTypes
            .FailingTypeNames([assembly], types => types.ShouldNot().HaveDependencyOn("Mono.Cecil"))
            .Order(StringComparer.Ordinal));
    }

    private static void AddFirst<TFirst>(List<TFirst> items, TFirst item) => items.Add(item);

    private static void AddSecond<TSecond>(List<TSecond> items, TSecond item) => items.Add(item);
}
