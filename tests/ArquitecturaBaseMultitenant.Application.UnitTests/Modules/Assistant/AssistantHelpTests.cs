using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantHelpTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static ServiceProvider Provider(ICultureCatalog? cultures = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICultureCatalog>(cultures ?? new JsonReferenceDataCatalog());
        ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.AssistantModule.AddAssistantModule(services);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("es", "Exportar mis datos", "correo verificado", "Privacidad")]
    [InlineData("en", "Export my data", "verified email", "Privacy")]
    public async Task Export_help_is_searchable_from_both_account_screens_but_not_platform(
        string language, string search, string requirement, string section)
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var context = new HelpArticleContext(Access.Consumer, language, ["personal.account", "business.account"], [], []);
        var query = new HelpArticleRequest(null, search);
        foreach (var access in new[] { Access.Consumer, Access.Business })
        {
            var current = context with { Access = access };
            var article = Assert.Single(await reader.SearchAsync(query, current, Ct));
            Assert.Equal(search, article.Title);
            Assert.Equal(article, Assert.Single(await reader.SearchAsync(new(null, $" {search.ToUpperInvariant()} "), current, Ct)));
            var related = await reader.SearchAsync(new(null, language == "es" ? "cuenta" : "account"), current, Ct);
            Assert.Contains(article, related);
            Assert.Contains(related, entry => entry.TopicKey == article.RouteKey);
            Assert.Equal(access == Access.Consumer ? "personal.account" : "business.account", article.RouteKey);
            var topic = Assert.Single(reader.Catalog, entry => entry.TopicKey == article.TopicKey);
            Assert.True(topic.OpenScreen);
            var request = new HelpArticleRequest(article.TopicKey, null);
            Assert.Empty(await reader.SearchAsync(request, context with { Access = access, Channel = CapabilityChannel.Mcp }, Ct));
            var linked = await reader.SearchAsync(request, context with { Access = access, Channel = CapabilityChannel.WhatsApp }, Ct);
            if (access == Access.Business) Assert.Equal(article, Assert.Single(linked));
            else Assert.Empty(linked);
            Assert.Contains(requirement, article.Text, StringComparison.Ordinal);
            Assert.Contains(section, article.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("dataExport=", article.Text, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Empty(await reader.SearchAsync(query, context with { Access = Access.Platform }, Ct));
    }

    [Theory]
    [InlineData("es", "no se pueden recuperar", "Dar de baja")]
    [InlineData("en", "cannot be recovered", "Deactivating")]
    public async Task Users_help_distinguishes_removal_from_deactivation(string language, string loss, string suspension)
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        const string topic = "business.users";
        var context = new HelpArticleContext(Access.Business, language, [topic], [Permissions.Users.Read], []);
        var article = Assert.Single(await reader.SearchAsync(new(topic, null), context, Ct));
        Assert.Contains(loss, article.Text, StringComparison.Ordinal);
        Assert.Contains(suspension, article.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_does_not_return_documents_in_a_language_disabled_in_the_catalog()
    {
        using var provider = Provider(new DisabledEnglishCatalog(new JsonReferenceDataCatalog()));
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var topic = reader.Catalog[0];
        var context = new HelpArticleContext(topic.Accesses[0], "en", [topic.RouteKey],
            topic.Permission is { } permission ? [permission] : [], topic.Module is { } module ? [module] : []);
        Assert.Empty(await reader.SearchAsync(new(topic.TopicKey, null), context, Ct));
        Assert.Single(await reader.SearchAsync(new(topic.TopicKey, null), context with { Language = "es" }, Ct));
    }

    private sealed class DisabledEnglishCatalog(ICultureCatalog inner) : ICultureCatalog
    {
        public async Task<IReadOnlyList<CultureCatalogEntry>> ListAsync(CancellationToken ct) =>
            (await inner.ListAsync(ct)).Select(row => row.LanguageCode == "en" ? row with { IsEnabled = false } : row).ToArray();
        public async Task<CultureCatalogEntry?> FindAsync(string code, CancellationToken ct) =>
            (await ListAsync(ct)).SingleOrDefault(row => row.Code == code);
    }

    [Fact]
    public async Task Trusted_help_is_bilingual_and_filters_access_routes_permissions_and_modules_before_reading()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var helpResources = reader.GetType().Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("AssistantHelp.", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(helpResources);
        Assert.All(helpResources, name =>
        {
            Assert.DoesNotContain('/', name);
            Assert.DoesNotContain('\\', name);
        });
        Assert.Contains(reader.Catalog, row => row.TopicKey == "business.roles");
        foreach (var metadata in reader.Catalog)
        {
            foreach (var language in new[] { "es", "en" })
            {
                var context = new HelpArticleContext(metadata.Accesses[0], language, [metadata.RouteKey],
                    metadata.PermissionChoices[0], metadata.RequiredModules);
                var document = Assert.Single(await reader.SearchAsync(new(metadata.TopicKey, null), context, Ct));
                Assert.Equal(metadata.Titles[language], document.Title);
                Assert.NotEmpty(document.Text);
                Assert.Equal(metadata.RouteKey, document.RouteKey);
                Assert.Empty(await reader.SearchAsync(new(metadata.TopicKey, null), context with { AllowedRoutes = [] }, Ct));
                if (metadata.PermissionChoices[0].Count > 0)
                    Assert.Empty(await reader.SearchAsync(new(metadata.TopicKey, null), context with { Permissions = [] }, Ct));
                foreach (var missing in metadata.RequiredModules)
                {
                    var partial = context with { Modules = [.. metadata.RequiredModules.Where(key => key != missing)] };
                    Assert.Empty(await reader.SearchAsync(new(metadata.TopicKey, null), partial, Ct));
                }
                var wrongAccess = metadata.Accesses.Contains(Access.Consumer) ? Access.Platform : Access.Consumer;
                if (!metadata.Accesses.Contains(wrongAccess))
                    Assert.Empty(await reader.SearchAsync(new(metadata.TopicKey, null), context with { Access = wrongAccess }, Ct));
            }
        }
    }

    /// <summary>La guía de carpetas les sirve a varias pantallas, cada una con su permiso: los mismos que abren el listado de carpetas.</summary>
    [Fact]
    public async Task The_folder_guide_is_read_with_any_permission_that_uses_folders_and_not_with_another()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var folders = reader.Catalog.Single(row => row.TopicKey == "forms.folders");
        var context = new HelpArticleContext(Access.Business, "es", [folders.RouteKey], [], ["forms"]);

        var listing = new FormFolderReadSource(null!, null!, null!).Capabilities.Single(read => read.Key == FormFolderReadSource.ListFolders);
        Assert.Equal(listing.AnyOfPermissions!.Order(StringComparer.Ordinal), folders.AnyOfPermissions.Order(StringComparer.Ordinal));
        foreach (var choice in folders.PermissionChoices)
            Assert.Single(await reader.SearchAsync(new(folders.TopicKey, null), context with { Permissions = choice }, Ct));
        Assert.Empty(await reader.SearchAsync(new(folders.TopicKey, null), context with { Permissions = ["audit.read"] }, Ct));
    }

    [Fact]
    public async Task Help_never_reads_chat_paths_or_returns_more_than_three_topics()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var context = new HelpArticleContext(Access.Platform, "en", reader.Catalog.Select(row => row.RouteKey).ToArray(),
            reader.Catalog.Where(row => row.Permission is not null).Select(row => row.Permission!).ToArray(), ["assistant", "whatsapp"]);
        Assert.Equal(3, (await reader.SearchAsync(new(null, null), context, Ct)).Count);
        Assert.Empty(await reader.SearchAsync(new("../../AGENTS.md", null), context, Ct));
        Assert.Empty(await reader.SearchAsync(new("C:/secrets", null), context, Ct));
        Assert.Empty(await reader.SearchAsync(new(null, new string('a', 101)), context, Ct));
    }
}
