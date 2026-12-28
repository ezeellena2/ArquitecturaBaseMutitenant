using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>VP-10. Un módulo instalado debe traer sus tres textos en cada idioma, sin caer al español para completar inglés.</summary>
public sealed class ModuleTextsTests
{
    [Fact]
    public void Every_installed_feature_has_its_own_texts_in_both_languages()
    {
        var contract = typeof(IFeatureDefinitionContributor);
        var contributors = contract.Assembly.GetTypes()
            .Where(type => !type.IsAbstract && contract.IsAssignableFrom(type))
            .Select(type => (IFeatureDefinitionContributor)Activator.CreateInstance(type, nonPublic: true)!).ToArray();
        var texts = new ModuleTexts(contributors);
        foreach (var source in contributors)
        {
            // Un manager nuevo evita que una consulta anterior haya cacheado el recurso neutro como traducción.
            var resources = new ResourceManager(source.Texts.BaseName, source.GetType().Assembly);
            var es = resources.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            var en = resources.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, false);
            foreach (var definition in source.Definitions)
            {
                var missing = Missing(definition.Key, (language, key) => (language == "en" ? en : es)?.GetString(key));
                Assert.True(missing.Length == 0, string.Join(Environment.NewLine, missing));
                AssertTranslation(texts, definition.Key, en!, CultureInfo.GetCultureInfo("en-US"));
                AssertTranslation(texts, definition.Key, es!, CultureInfo.GetCultureInfo("es-AR"));
            }
        }
    }

    [Fact]
    public void A_new_module_needs_the_complete_set_even_when_one_language_is_complete()
    {
        Assert.Empty(Missing("demo", (_, _) => "Texto"));
        Assert.Equal(["en: Module.demo.WhenOff"], Missing("demo", (language, key) =>
            language == "en" && key == "Module.demo.WhenOff" ? " " : "Texto"));
        Assert.Equal(6, Missing("demo", (_, _) => null).Length);
    }

    private static void AssertTranslation(ModuleTexts texts, string key, ResourceSet expected, CultureInfo culture)
    {
        Assert.Equal(expected.GetString($"Module.{key}.Name"), texts.Name(key, culture));
        Assert.Equal(expected.GetString($"Module.{key}.Description"), texts.Description(key, culture));
        Assert.Equal(expected.GetString($"Module.{key}.WhenOff"), texts.WhenOff(key, culture));
    }

    private static string[] Missing(string feature, Func<string, string, string?> read) =>
        [.. from language in new[] { "es", "en" }
            from suffix in new[] { "Name", "Description", "WhenOff" }
            let key = $"Module.{feature}.{suffix}"
            where string.IsNullOrWhiteSpace(read(language, key))
            select $"{language}: {key}"];
}
