using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Help;

/// <summary>Only trusted embedded manifest paths can be read; the chat supplies topic/search, never a path.</summary>
internal sealed class RepositoryHelpArticleReader(ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData.ICultureCatalog cultures) : IHelpArticleReader
{
    private static readonly Assembly Assembly = typeof(RepositoryHelpArticleReader).Assembly;
    private static readonly JsonSerializerOptions ManifestOptions = CreateOptions();
    private static readonly ManifestArticle[] Articles = LoadManifest();
    public IReadOnlyList<HelpArticleMetadata> Catalog { get; } = Articles.Select(article => article.Metadata).ToArray();

    public async Task<IReadOnlyList<HelpArticleDocument>> SearchAsync(HelpArticleRequest request, HelpArticleContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var languages = (await cultures.ListAsync(ct)).Where(culture => culture.IsEnabled).Select(culture => culture.LanguageCode).Distinct(StringComparer.Ordinal).ToArray();
        if (!languages.Contains(context.Language, StringComparer.Ordinal) || request.Search?.Length > 100 || request.TopicKey?.Length > 100) return [];
        if (Articles.Any(article => languages.Any(language => !article.Files.ContainsKey(language) || !article.Titles.ContainsKey(language)
            || !article.Keywords.ContainsKey(language))))
            throw new InvalidOperationException("Each enabled catalog language requires a help translation.");
        var words = Words(request.Search ?? string.Empty);
        if (words.Length == 0 && !string.IsNullOrWhiteSpace(request.Search)) return [];
        var available = Articles.Where(article => context.Allows(article.Metadata)
            && context.AllowedRoutes.Contains(article.RouteKey, StringComparer.Ordinal)
            && (request.TopicKey is null || article.TopicKey == request.TopicKey))
            .Select(article => article.Documents[context.Language]).ToArray();
        var title = request.Search?.Trim();
        var exact = available.Where(entry => string.Equals(entry.Document.Title, title, StringComparison.OrdinalIgnoreCase)).ToArray();
        var matches = (exact.Length > 0 ? exact : available)
            .Select(entry => (entry.Document, Relevance: entry.Score(words)))
            .Where(match => words.Length == 0 || match.Relevance > 0)
            .OrderByDescending(match => match.Relevance).ThenBy(match => match.Document.TopicKey, StringComparer.Ordinal)
            .Take(3);
        return [.. matches.Select(match => match.Document)];
    }

    private static string[] Words(string value) => IdentifierNormalizer.ToAsciiIdentifier(value, ' ')
        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();

    // Los textos públicos del ensamblado se indexan una vez. Los accesos, permisos y módulos se evalúan en cada consulta.
    private sealed record IndexedArticle(HelpArticleDocument Document, string[] Topics, string[] Body)
    {
        public int Score(string[] words) => words.Sum(word => Topics.Contains(word, StringComparer.Ordinal) ? 4
            : word.Length >= 3 && Body.Contains(word, StringComparer.Ordinal) ? 1 : 0);

        public static IndexedArticle Read(string topic, string route, string title, string[] keywords, string file)
        {
            using var stream = Assembly.GetManifestResourceStream(ResourceName(file))
                ?? throw new InvalidOperationException("A help article declared by the trusted manifest is missing.");
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd();
            return new(new(topic, route, title, text), Words($"{topic} {title} {string.Join(' ', keywords)}"), Words(text));
        }
    }

    private static string ResourceName(string path)
    {
        if (path.Contains("..", StringComparison.Ordinal) || path.Contains(':') || path.StartsWith('/') || path.Contains('\\')
            || !path.EndsWith(".md", StringComparison.Ordinal)) throw new InvalidOperationException("The trusted help manifest contains an invalid relative path.");
        return "AssistantHelp." + path.Replace('/', '.');
    }

    private static ManifestArticle[] LoadManifest()
    {
        var articles = Assembly.GetManifestResourceNames().Where(name => name.StartsWith("AssistantHelp.", StringComparison.Ordinal)
            && name.EndsWith(".index.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal).SelectMany(name =>
        {
            using var stream = Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException("The trusted help manifest is missing.");
            return JsonSerializer.Deserialize<ManifestArticle[]>(stream, ManifestOptions)
                ?? throw new InvalidOperationException("The trusted help manifest is invalid.");
        }).ToArray();
        if (articles.Length == 0) throw new InvalidOperationException("The trusted help catalog is empty.");
        if (articles.Select(article => article.TopicKey).Distinct(StringComparer.Ordinal).Count() != articles.Length)
            throw new InvalidOperationException("Help topic keys must be unique.");
        return articles;
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter<Access>());
        return options;
    }

    private sealed record ManifestArticle(string TopicKey, string RouteKey, IReadOnlyList<Access> Accesses, string? Permission,
        string? Module, Dictionary<string, string> Titles, Dictionary<string, string> Files, Dictionary<string, string[]> Keywords,
        IReadOnlyList<string>? AnyOfPermissions = null, bool ForIntegrations = false, IReadOnlyList<string>? AlsoRequires = null,
        bool Personal = false, bool OpenScreen = false)
    {
        internal Dictionary<string, IndexedArticle> Documents { get; } = Files.ToDictionary(pair => pair.Key,
            pair => IndexedArticle.Read(TopicKey, RouteKey, Titles[pair.Key], Keywords[pair.Key], pair.Value), StringComparer.Ordinal);

        internal HelpArticleMetadata Metadata { get; } = new(TopicKey, RouteKey, Accesses, Permission, Module)
        {
            AnyOfPermissions = AnyOfPermissions ?? [],
            ForIntegrations = ForIntegrations,
            AlsoRequires = AlsoRequires ?? [],
            Titles = Titles,
            Exposure = Personal ? CapabilityExposure.Person : CapabilityExposure.Organization,
            OpenScreen = OpenScreen,
        };
    }
}
