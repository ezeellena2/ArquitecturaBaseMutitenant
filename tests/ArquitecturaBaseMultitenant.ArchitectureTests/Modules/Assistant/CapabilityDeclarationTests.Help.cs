using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.ArchitectureTests.Modules.Assistant;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Las pantallas deben indicar una ayuda que la misma persona pueda leer con el acceso y los permisos que las abren.</summary>
public sealed partial class CapabilityDeclarationTests
{
    [Fact]
    public void Every_screen_offers_readable_help_for_each_of_its_permission_paths()
    {
        using var provider = HelpArticleCatalogTests.Provider();
        var catalog = provider.GetRequiredService<IHelpArticleReader>().Catalog.ToDictionary(row => row.TopicKey, StringComparer.Ordinal);
        var issues = new List<string>();
        foreach (var (screen, _) in DeclaredScreens())
        {
            foreach (var topic in screen.HelpTopics)
                if (!catalog.ContainsKey(topic)) issues.Add($"{screen.Key} declara un artículo inexistente ({topic}).");
            var paths = screen.AnyOfPermissions is { Count: > 0 } anyOf
                ? anyOf.Select(choice => EffectiveOf([.. screen.Permissions, choice])).ToArray()
                : [EffectiveOf(screen.Permissions)];
            // Esta ayuda se consulta desde el propio Asistente, que debe estar habilitado en el acceso actual.
            foreach (var granted in paths)
                if (!screen.HelpTopics.Any(key => catalog.TryGetValue(key, out var article)
                    && article.IsVisibleTo(screen.Access, granted, [.. screen.Modules, "assistant"])))
                    issues.Add($"{screen.Key} sin ayuda para {screen.Access} con [{string.Join(", ", granted)}].");
        }
        Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));
    }
}
