using System.Reflection;
using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Los módulos instalados, derivados de los namespaces <c>ArquitecturaBaseMultitenant.&lt;Capa&gt;.Modules.&lt;Nombre&gt;</c>
/// de Application, Infrastructure y Api: un módulo nuevo aparece solo y uno retirado deja de aparecer, sin una lista escrita a
/// mano. Su dominio vive en <c>ArquitecturaBaseMultitenant.Domain.&lt;Nombre&gt;</c>.
/// </summary>
internal static partial class InstalledModules
{
    public static IReadOnlyList<string> Names { get; } = new[] { "Application", "Infrastructure", "Api" }
        .SelectMany(layer => Assembly.Load("ArquitecturaBaseMultitenant." + layer).GetTypes())
        .Select(type => ModuleOf(type.Namespace ?? string.Empty))
        .OfType<string>()
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToArray();

    /// <summary>El módulo de un namespace o de un tipo de una carpeta <c>Modules</c>, o null si es del núcleo.</summary>
    public static string? ModuleOf(string namespaceOrType)
    {
        var match = ModuleNamespace().Match(namespaceOrType);
        return match.Success ? match.Groups["module"].Value : null;
    }

    [GeneratedRegex(@"^ArquitecturaBaseMultitenant\.[^.]+\.Modules\.(?<module>[A-Za-z][A-Za-z0-9]*)(?:\.|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ModuleNamespace();
}
