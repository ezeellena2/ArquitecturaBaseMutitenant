using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using DomainResult = ArquitecturaBaseMultitenant.Domain.Results.Result;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>
/// La ayuda autorizada de la organización (E26, B6), como herramienta (<c>org_help_v1</c>) y como recursos MCP
/// (<c>help://&lt;topicKey&gt;</c>). Los dos caminos filtran con <see cref="HelpArticleMetadata.IsVisibleTo"/>, con los permisos y
/// los módulos de la credencial en ese momento.
/// </summary>
internal sealed class McpHelpTool(IHelpArticleReader help, ICurrentUser currentUser, IPermissionService permissions, IFeatureService features,
    ITenantAvailability availability, ITenantContext tenant)
{
    internal const string Name = "org_help_v1";
    internal const string UriPrefix = "help://";

    internal static Tool Describe() => new()
    {
        Name = Name,
        Description = McpTexts.Get("Help"),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false },
        InputSchema = JsonSerializer.SerializeToElement(McpSchemas.Object(new JsonObject
        {
            ["topicKey"] = McpSchemas.Text(80),
            ["search"] = McpSchemas.Text(CapabilityLimits.MaxTextLength),
            ["language"] = McpSchemas.EnumOf(["es", "en"]),
        })),
    };

    /// <summary>Los artículos del tema o de la búsqueda. Sin pedir ninguno, o si nada coincide, los temas que se pueden pedir.</summary>
    internal async Task<Result<object>> SearchAsync(JsonElement arguments, JsonSerializerOptions json, CancellationToken ct)
    {
        HelpInput input;
        try
        {
            input = arguments.Deserialize<HelpInput>(json)!;
        }
        catch (JsonException)
        {
            return Invalid("topicKey");
        }

        if (await BuildContextAsync(input.Language, ct) is not { } context) return CapabilityErrors.NotAvailable;

        var asked = !string.IsNullOrWhiteSpace(input.TopicKey) || !string.IsNullOrWhiteSpace(input.Search);
        var (articles, latest) = asked ? await ReadAsync(new HelpArticleRequest(input.TopicKey, input.Search), context, ct)
            : (Array.Empty<HelpArticleDocument>(), context);
        if (latest is null) return CapabilityErrors.NotAvailable;
        if (articles.Count > 0)
            return DomainResult.Success<object>(new { articles = articles.Select(article => new { article.TopicKey, article.Title, article.Text }).ToArray() });

        return DomainResult.Success<object>(new
        {
            articles = Array.Empty<object>(),
            topics = Visible(latest).Select(article => new { article.TopicKey, Title = article.Titles[latest.Language] }).ToArray(),
        });
    }

    internal async ValueTask<ListResourcesResult> ListResourcesAsync(CancellationToken ct)
    {
        if (await BuildContextAsync(language: null, ct) is not { } context) return new ListResourcesResult { Resources = [] };

        return new ListResourcesResult
        {
            Resources = Visible(context).Select(article => new Resource
            {
                Uri = UriPrefix + article.TopicKey,
                Name = article.Titles[context.Language],
                MimeType = "text/markdown",
            }).ToList(),
        };
    }

    internal async ValueTask<ReadResourceResult> ReadResourceAsync(ReadResourceRequestParams? request, CancellationToken ct)
    {
        var uri = request?.Uri;
        if (string.IsNullOrWhiteSpace(uri) || !uri.StartsWith(UriPrefix, StringComparison.Ordinal)
            || await BuildContextAsync(language: null, ct) is not { } context
            || !Visible(context).Any(article => UriPrefix + article.TopicKey == uri))
            throw ResourceNotFound();

        // En mantenimiento o sin sus datos no se lee, como con las herramientas (E10-H, K1). Un recurso no tiene otro resultado que su texto: el
        // motivo va como error del protocolo.
        if ((await availability.GetAsync(tenant.RequiredTenantId, ct)).Rejection is { } paused)
            throw Refusal(ErrorTexts.Get(paused.Code), McpErrorCode.InternalError, paused.Code);

        var article = (await ReadAsync(new HelpArticleRequest(uri[UriPrefix.Length..], null), context, ct)).Articles.SingleOrDefault()
            ?? throw ResourceNotFound();

        return new ReadResourceResult
        {
            Contents =
            [
                new TextResourceContents
                {
                    Uri = UriPrefix + article.TopicKey,
                    MimeType = "text/markdown",
                    Text = article.Text,
                },
            ],
        };
    }

    private IEnumerable<HelpArticleMetadata> Visible(HelpArticleContext context) => help.Catalog
        .Where(context.Allows)
        .OrderBy(article => article.TopicKey, StringComparer.Ordinal);

    // Los permisos y los módulos pudieron cambiar mientras se leía el texto: antes de entregarlo se miran de nuevo.
    private async Task<(IReadOnlyList<HelpArticleDocument> Articles, HelpArticleContext? Current)> ReadAsync(
        HelpArticleRequest request, HelpArticleContext context, CancellationToken ct)
    {
        var found = await help.SearchAsync(request, context, ct);
        if (await BuildContextAsync(context.Language, ct) is not { } now) return ([], null);

        var allowed = Visible(now).Select(article => article.TopicKey).ToHashSet(StringComparer.Ordinal);
        return (found.Where(article => allowed.Contains(article.TopicKey)).ToArray(), now);
    }

    private async Task<HelpArticleContext?> BuildContextAsync(string? language, CancellationToken ct)
    {
        if (currentUser.IntegrationCredentialId is not { } credentialId || currentUser.Access != Access.Business
            || !await features.IsEnabledAsync(IntegrationsFeature.Key, ct))
            return null;

        var business = await permissions.GetIntegrationPermissionsAsync(credentialId, ct);
        if (business.TenantId is null) return null;

        var modules = new List<string>();
        foreach (var module in help.Catalog.Where(article => article.ForIntegrations)
            .SelectMany(article => article.RequiredModules).Distinct(StringComparer.Ordinal))
            if (await features.IsEnabledAsync(module, ct)) modules.Add(module);

        var routes = help.Catalog
            .Where(article => article.IsVisibleToIntegration(business, modules))
            .Select(article => article.RouteKey)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new HelpArticleContext(Access.Business, ResolveLanguage(language), routes, business.Assigned, modules) { Credential = business, Channel = CapabilityChannel.Mcp };
    }

    private static string ResolveLanguage(string? requested)
    {
        if (requested is "es" or "en") return requested;
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
    }

    private static McpProtocolException ResourceNotFound() =>
        Refusal(McpTexts.Get("ResourceNotFound"), McpErrorCode.ResourceNotFound, "Integrations.Resource.NotFound");

    private static McpProtocolException Refusal(string text, McpErrorCode kind, string code) => new(text, kind) { Data = { ["code"] = code } };

    private static ValidationError Invalid(string field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [ValidationError.ErrorCode] });

    private sealed record HelpInput(string? TopicKey, string? Search, string? Language);
}
