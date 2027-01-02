using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Modules.Assistant;

/// <summary>El catálogo de ayuda que viaja con la aplicación tiene pasos y se encuentra con preguntas reales en cada idioma.</summary>
public sealed class HelpArticleCatalogTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Capability_guides_are_scoped_to_their_access_and_never_published_to_a_credential()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        (string Route, Access Access, string? Permission)[] cases =
        [
            ("personal.assistant.capabilities", Access.Consumer, null),
            ("business.assistant.capabilities", Access.Business, Permissions.Assistant.Use),
            ("platform.assistant.capabilities", Access.Platform, PlatformPermissions.Assistant.Use),
            ("platform.assistant.catalog", Access.Platform, PlatformPermissions.Assistant.Read),
        ];
        foreach (var (route, access, permission) in cases)
        {
            var topic = Assert.Single(reader.Catalog, item => item.RouteKey == route);
            Assert.False(topic.ForIntegrations);
            var request = new HelpArticleRequest(topic.TopicKey, null);
            var context = new HelpArticleContext(access, "es", [route], permission is null ? [] : [permission], ["assistant"]);
            Assert.Single(await reader.SearchAsync(request, context, Ct));
            Assert.Single(await reader.SearchAsync(request, context with { Language = "en" }, Ct));
            if (permission is not null) Assert.Empty(await reader.SearchAsync(request, context with { Permissions = [] }, Ct));
            Assert.Empty(await reader.SearchAsync(request, context with { Access = access == Access.Business ? Access.Consumer : Access.Business }, Ct));
        }
    }

    [Fact]
    public async Task Connecting_a_client_is_explained_only_to_the_person_managing_integrations()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var topic = reader.Catalog.Single(row => row.TopicKey == "integrations.connect");
        var context = new HelpArticleContext(Access.Business, "es", ["business.integrations.connect"],
            [Permissions.Integrations.Manage], ["integrations"]);
        var request = new HelpArticleRequest(topic.TopicKey, null);
        var document = Assert.Single(await reader.SearchAsync(request, context, Ct));
        Assert.Contains("Probar la conexión", document.Text, StringComparison.Ordinal);
        var changes = await reader.SearchAsync(new HelpArticleRequest(null, "hacer cambios desde Claude"), context, Ct);
        Assert.Contains(changes, row => row.Text.Contains("/mcp/vistas", StringComparison.Ordinal));
        Assert.Empty(await reader.SearchAsync(request, context with { Permissions = [] }, Ct));
        Assert.False(topic.ForIntegrations);
    }

    [Fact]
    public void Integration_help_requires_explicit_publication_and_one_complete_company_grant()
    {
        using var provider = Provider();
        var catalog = provider.GetRequiredService<IHelpArticleReader>().Catalog.ToDictionary(row => row.TopicKey, StringComparer.Ordinal);
        var companies = new Dictionary<Guid, IReadOnlyList<string>>
        {
            [Guid.NewGuid()] = [Permissions.Company.Members.Read],
            [Guid.NewGuid()] = [Permissions.Company.Members.Manage],
        };
        var granted = new BusinessPermissions([], companies, []) { TenantId = Guid.NewGuid() };
        var members = catalog["business.members"];
        Assert.True(members.IsVisibleToIntegration(granted, []));
        Assert.False(members.IsVisibleToIntegration(granted with { TenantId = null }, []));
        var both = members with { AnyOfPermissions = [Permissions.Company.Members.Manage] };
        Assert.False(both.IsVisibleToIntegration(granted, []));
        Assert.False((members with { ForIntegrations = false }).IsVisibleToIntegration(granted, []));
        Assert.True(catalog["business.account"].IsVisibleTo(Access.Business, [], []));
        Assert.False(catalog["business.account"].IsVisibleToIntegration(granted, []));
        Assert.False(catalog["whatsapp.chats"].IsVisibleToIntegration(granted, ["whatsapp"]));
        foreach (var permission in new[] { Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal })
            Assert.True(catalog["whatsapp.chats"].IsVisibleToIntegration(granted with { Assigned = [permission] }, ["whatsapp"]));
    }

    internal static ServiceProvider Provider() => new ServiceCollection()
        .AddSingleton<ICultureCatalog>(new JsonReferenceDataCatalog())
        .AddAssistantModule()
        .BuildServiceProvider();

    [Theory]
    [InlineData("es", Access.Business, "¿Cómo cambio la letra y los colores?", "business.brand")]
    [InlineData("es", Access.Business, "tipografía", "business.brand")]
    [InlineData("en", Access.Business, "brand colors and font", "business.brand")]
    [InlineData("en", Access.Business, "typeface", "business.brand")]
    [InlineData("es", Access.Business, "¿Cómo cambio el logo?", "business.publicpage")]
    [InlineData("es", Access.Business, "LOGOTIPO", "business.publicpage")]
    [InlineData("es", Access.Business, "invitar", "business.users")]
    [InlineData("es", Access.Business, "exportar respuestas", "forms.records")]
    [InlineData("es", Access.Business, "¿Cómo creo un rol?", "business.roles")]
    [InlineData("es", Access.Business, "¿Cómo silencio los avisos de un solo pedido?", "helpdesk.requests")]
    [InlineData("es", Access.Business, "ver la auditoria", "business.audit")]
    [InlineData("es", Access.Business, "¿Dónde veo una invitación vencida?", "business.users")]
    [InlineData("es", Access.Business, "carpetas de catalogos", "forms.folders")]
    [InlineData("es", Access.Business, "volver a abrir un documento", "forms.documents")]
    [InlineData("es", Access.Business, "enviar una difusión", "whatsapp.broadcasts")]
    [InlineData("es", Access.Consumer, "agregar un método de ingreso", "identity.signin")]
    [InlineData("es", Access.Platform, "recuperar una cuenta", "platform.recoveries")]
    [InlineData("en", Access.Business, "How do I upload a logo?", "business.publicpage")]
    [InlineData("en", Access.Business, "invite a user", "business.users")]
    [InlineData("en", Access.Business, "export responses to Excel", "forms.records")]
    public async Task Questions_find_their_topic_among_all_visible_articles(string language, Access access, string question, string expected)
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var catalog = reader.Catalog;
        var context = new HelpArticleContext(access, language, [.. catalog.Select(item => item.RouteKey)],
            [.. catalog.SelectMany(item => item.PermissionChoices).SelectMany(choice => choice).Distinct(StringComparer.Ordinal)],
            [.. catalog.Select(item => item.Module).OfType<string>().Distinct(StringComparer.Ordinal)]);

        var matches = await reader.SearchAsync(new(null, question), context, Ct);

        Assert.InRange(matches.Count, 1, 3);
        Assert.Contains(matches, article => article.TopicKey == expected);
        Assert.All(matches, article => Assert.Equal(catalog.Single(row => row.TopicKey == article.TopicKey).Titles[language], article.Title));
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public async Task Every_topic_has_numbered_instructions_in_each_language(string language)
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        Assert.NotEmpty(reader.Catalog);
        var missing = new List<string>();
        foreach (var row in reader.Catalog)
        {
            var context = new HelpArticleContext(row.Accesses[0], language, [row.RouteKey],
                row.PermissionChoices[0], row.RequiredModules);
            var article = Assert.Single(await reader.SearchAsync(new(row.TopicKey, null), context, Ct));
            var lines = article.Text.Split('\n', StringSplitOptions.TrimEntries);
            var first = Array.FindIndex(lines, line => line.StartsWith("1. ", StringComparison.Ordinal) && line.Length > 3);
            if (first < 0 || !lines.Skip(first + 1).Any(line => line.StartsWith("2. ", StringComparison.Ordinal) && line.Length > 3))
                missing.Add(row.TopicKey);
        }
        Assert.Empty(missing);
    }

    [Fact]
    public async Task Matching_a_word_in_the_body_cannot_reveal_a_hidden_article()
    {
        using var provider = Provider();
        var reader = provider.GetRequiredService<IHelpArticleReader>();
        var topic = reader.Catalog.Single(row => row.TopicKey == "forms.documents");
        var allowed = new HelpArticleContext(Access.Business, "es", [topic.RouteKey], topic.PermissionChoices[0], ["forms"]);
        var request = new HelpArticleRequest(null, "clasificar");

        Assert.Equal(topic.TopicKey, Assert.Single(await reader.SearchAsync(request, allowed, Ct)).TopicKey);
        Assert.Empty(await reader.SearchAsync(request, allowed with { Permissions = [] }, Ct));
        Assert.Empty(await reader.SearchAsync(request, allowed with { Modules = [] }, Ct));
        Assert.Empty(await reader.SearchAsync(request, allowed with { AllowedRoutes = [] }, Ct));
        Assert.Empty(await reader.SearchAsync(request, allowed with { Access = Access.Consumer }, Ct));
        Assert.Empty(await reader.SearchAsync(request with { TopicKey = "business.users" }, allowed, Ct));
    }
}
