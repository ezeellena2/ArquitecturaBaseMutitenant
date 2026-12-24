using System.Reflection;
using Mono.Cecil;
using NetArchTest.Rules;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Evalúa una regla de NetArchTest por grupos de tipos. NetArchTest mira cada tipo por separado, pero retiene el IL de todos
/// hasta terminar: con Infrastructure, más de 2 GB. Acá se suelta el de un grupo antes de leer el siguiente, y los tipos que
/// no cumplen son los mismos.
/// </summary>
internal static class GroupedTypes
{
    private const int Groups = 32;

    public static IReadOnlyList<string> FailingTypeNames(IEnumerable<Assembly> assemblies, Func<PredicateList, ConditionList> rule)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(rule);

        var types = Types.InAssemblies(assemblies);
        var failing = new List<string>();
        for (var index = 0; index < Groups; index++)
        {
            var group = new Group(index);
            failing.AddRange(rule(types.That().MeetCustomRule(group)).GetResult().FailingTypeNames ?? []);
            group.ReleaseBodies();
        }

        return failing;
    }

    private sealed class Group(int index) : ICustomRule
    {
        private readonly List<TypeDefinition> _types = [];

        public bool MeetsRule(TypeDefinition type)
        {
            if (type.MetadataToken.RID % Groups != index)
            {
                return false;
            }

            _types.Add(type);
            return true;
        }

        public void ReleaseBodies()
        {
            foreach (var method in _types.SelectMany(WithNested).SelectMany(type => type.Methods))
            {
                method.Body = null;
            }
        }

        // NetArchTest lee los tipos que genera el compilador (una lambda, un async) junto con el que los contiene.
        private static IEnumerable<TypeDefinition> WithNested(TypeDefinition type) =>
            type.NestedTypes.SelectMany(WithNested).Prepend(type);
    }
}
