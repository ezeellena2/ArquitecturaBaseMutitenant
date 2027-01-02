using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Habla con una instalación fija de Jira. Un fallo nunca devuelve cuerpos, rutas, etiquetas ni secretos.</summary>
internal sealed partial class JiraTicketClient(HttpClient http, IOptions<HelpdeskOptions> options, TimeProvider clock, string? accountId = null)
    : IHelpdeskTicketClient, IHelpdeskConversationClient, IHelpdeskInterventionClient
{
    private const string IssuePath = "rest/api/3/issue";
    private const string SearchPath = "rest/api/3/search/jql";
    private const int PageSize = IHelpdeskTicketClient.PageSize;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
    };

    // Cada operación abre un cliente para una única conexión. Sus páginas comparten el destino verificado.
    private Uri? resolvedApi;
    private HelpdeskJiraOptions Jira => options.Value.Jira;
    private string Customer => options.Value.CustomerLabel!;
    private string ProjectQuery => $"project = SOP AND labels = \"{Customer}\"";

    private string RequestQuery(HelpdeskTicketTarget target) =>
        $"{ProjectQuery} AND labels = \"{target.OrganizationLabel}\" AND labels = \"{target.RequestLabel}\"";

    private static bool IsCompleteSearch(Page page) =>
        page is { Issues: { Length: <= PageSize } issues, IsLast: true, NextPageToken: null, StartAt: null or 0 }
        && page.WarningMessages is not { Length: > 0 } && page.ErrorMessages is not { Length: > 0 }
        && page.Errors is not { Count: > 0 }
        && (page.MaxResults is null || page.MaxResults > 0 && issues.Length <= page.MaxResults)
        && (page.Total is null || page.Total == issues.Length);

    public async Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        if (!target.IsValid) return new(HelpdeskTicketOutcome.Inaccessible);
        return await FindIssueAsync(RequestQuery(target), item => Match(item, out var actual) && actual == target, ct);
    }

    private async Task<HelpdeskTicketResult> FindIssueAsync(string query, Func<Issue, bool> matches, CancellationToken ct)
    {
        var body = new
        {
            jql = query,
            fields = new[] { "project", "labels" },
            maxResults = 2,
        };
        var response = await SendAsync(HttpMethod.Post, SearchPath, body, ct);
        if (response.Page is not { Issues: { } issues } page) return response.Failure;
        if (issues.Length > 1 || page.Total > 1 || (issues.Length == 1 && page.IsLast == false))
            return new(HelpdeskTicketOutcome.Ambiguous);
        if (!IsCompleteSearch(page)) return new(HelpdeskTicketOutcome.Unavailable);
        if (issues.Length == 0) return new(HelpdeskTicketOutcome.Missing);
        var item = issues[0];
        return item is not null && matches(item)
            ? new(HelpdeskTicketOutcome.Linked, item.Id, item.Key)
            : new(HelpdeskTicketOutcome.Inaccessible);
    }

    public async Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
    {
        if (!draft.Target.IsValid || !Enum.IsDefined(draft.Type)) return new(HelpdeskTicketOutcome.Inaccessible);
        var typeId = draft.Type == HelpdeskRequestType.Problem ? Jira.ProblemIssueTypeId : Jira.ImprovementIssueTypeId;
        // Jira pone como informante a la cuenta que crea. Mandarlo exigiría además el permiso de modificar informantes.
        var fields = new Dictionary<string, object>
        {
            ["project"] = new { key = Jira.ProjectKey },
            ["issuetype"] = new { id = typeId },
            ["summary"] = draft.Title,
            ["description"] = Description(draft),
            ["labels"] = new[] { Customer, draft.Target.OrganizationLabel, draft.Target.RequestLabel },
        };
        if (draft.Classification is { } choice)
        {
            if (choice.PriorityId is { } priority) fields.Add("priority", new { id = priority });
            if (choice.ComponentId is { } component) fields.Add("components", new[] { new { id = component } });
        }
        var body = new { fields };
        var response = await SendJsonAsync<Issue>(HttpMethod.Post, IssuePath, body, HttpStatusCode.Created, ct,
            classified: draft.Classification is not null);
        if (response.ClassificationRejected)
        {
            // El rechazo es definitivo solo para las opciones. El despacho recibe un único resultado.
            fields.Remove("priority");
            fields.Remove("components");
            response = await SendJsonAsync<Issue>(HttpMethod.Post, IssuePath, body, HttpStatusCode.Created, ct);
        }
        if (response.Data is not { } issue) return response.Failure;
        return IdentityMatches(issue) ? new(HelpdeskTicketOutcome.Linked, issue.Id, issue.Key)
            : new(HelpdeskTicketOutcome.Uncertain, RetryAfter: response.Failure.RetryAfter);
    }

    public async Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
    {
        if (!target.IsValid || !NumericId(jiraId)) return new(HelpdeskTicketOutcome.Inaccessible);
        return await ReadIssueAsync(jiraId, issue => Match(issue, out var actual) && actual == target, ct);
    }

    private async Task<HelpdeskTicketResult> ReadIssueAsync(string jiraId, Func<Issue, bool> matches, CancellationToken ct)
    {
        var response = await SendAsync(HttpMethod.Get, $"{IssuePath}/{jiraId}?fields=project,labels,status,updated", null, ct);
        if (response.Issue is not { } issue) return response.Failure;
        if (issue.Id != jiraId || !matches(issue))
            return new(HelpdeskTicketOutcome.Inaccessible);
        var status = StatusOf(issue.Fields?.Status?.StatusCategory?.Key);
        if (status is null || Updated(issue.Fields?.Updated) is not { } updated)
            return new(HelpdeskTicketOutcome.Unavailable);
        return new(HelpdeskTicketOutcome.Linked, issue.Id, issue.Key, updated, status);
    }

    public async Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct)
    {
        var body = new Dictionary<string, object>
        {
            ["jql"] = $"{ProjectQuery} AND updated >= -35d ORDER BY updated ASC, id ASC",
            ["fields"] = new[] { "project", "labels", "updated" },
            ["maxResults"] = PageSize,
        };
        if (nextPageToken is not null) body.Add("nextPageToken", nextPageToken);
        var response = await SendAsync(HttpMethod.Post, SearchPath, body, ct);
        if (response.Page is not { Issues: { } issues, IsLast: { } last } page)
            return new(response.Failure.Outcome, [], RetryAfter: response.Failure.RetryAfter);
        if (issues.Length > PageSize || (last ? page.NextPageToken is not null
            : issues.Length == 0 || string.IsNullOrWhiteSpace(page.NextPageToken) || nextPageToken == page.NextPageToken))
            return new(HelpdeskTicketOutcome.Unavailable, []);

        var changes = new List<HelpdeskTicketChange>(issues.Length);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var issue in issues)
        {
            // Las fallas de Plataforma y lo que se cargó a mano llevan la etiqueta de la instalación, pero no son pedidos.
            if (!IsInstalled(issue)) return new(HelpdeskTicketOutcome.Inaccessible, []);
            _ = Match(issue, out var target);
            if (!seen.Add(issue.Id!) || Updated(issue.Fields?.Updated) is not { } updated)
                return new(HelpdeskTicketOutcome.Unavailable, []);
            changes.Add(new(target, issue.Id!, updated));
        }
        return new(HelpdeskTicketOutcome.Linked, changes, page.NextPageToken);
    }

    // El contrato de entrada ya sustituyó los identificadores y descartó pantallas, rutas y trazas sin validar.
    private static object Description(HelpdeskTicketDraft draft)
    {
        var paragraphs = TextLines(draft.Description).ToList();
        foreach (var item in new[] { draft.OrganizationName, draft.Screen, draft.ScreenPath, draft.ApiVersion, draft.LastTraceId })
            if (!string.IsNullOrWhiteSpace(item)) paragraphs.Add(Paragraph(item));
        paragraphs.Add(new
        {
            type = "paragraph",
            content = new[] { new { type = "text", text = draft.InboxUrl, marks = new[] { new { type = "link", attrs = new { href = draft.InboxUrl } } } } },
        });
        return new { type = "doc", version = 1, content = paragraphs };

    }

    private static object Paragraph(string text) => new { type = "paragraph", content = new[] { new { type = "text", text } } };

    // Al faltar la configuración, el módulo se retira sin registrar su validador. No armar una llamada parcial.
    private Uri? ConfiguredSite()
    {
        if (!Uri.TryCreate(Jira.BaseUrl, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps
            || site.UserInfo.Length != 0 || site.AbsolutePath != "/" || site.Query.Length != 0 || site.Fragment.Length != 0
            || Jira.ProjectKey != "SOP" || string.IsNullOrWhiteSpace(Customer)
            || !Customer.StartsWith("cliente-", StringComparison.Ordinal) || !Customer["cliente-".Length..].All(char.IsAsciiLetterOrDigit)
            || string.IsNullOrWhiteSpace(Jira.AccountEmail) || string.IsNullOrWhiteSpace(Jira.ApiToken))
            return null;
        return site;
    }

    private async Task<Reply> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (path == SearchPath)
        {
            var page = await SendJsonAsync<Page>(method, path, body, HttpStatusCode.OK, ct);
            return new(page.Failure, Page: page.Data);
        }
        var issue = await SendJsonAsync<Issue>(method, path, body, HttpStatusCode.OK, ct);
        return new(issue.Failure, Issue: issue.Data);
    }

    private async Task<JsonReply<T>> SendJsonAsync<T>(HttpMethod method, string path,
        object? body, HttpStatusCode expected, CancellationToken ct, bool classified = false) where T : class
    {
        if (ConfiguredSite() is not { } site) return new(new(HelpdeskTicketOutcome.Unavailable));
        resolvedApi ??= await JiraApiResolver.ResolveAsync(http, site, Jira.AccountEmail!, ct);
        if (resolvedApi is null) return new(new(HelpdeskTicketOutcome.Unavailable));
        using var request = new HttpRequestMessage(method, new Uri(resolvedApi, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Jira.AccountEmail}:{Jira.ApiToken}")));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());

        var create = method == HttpMethod.Post && path != SearchPath;
        var unknown = create ? HelpdeskTicketOutcome.Uncertain : HelpdeskTicketOutcome.Unavailable;
        TimeSpan? retryAfter = null;
        try
        {
            using var response = await http.SendAsync(request, ct);
            var retry = response.Headers.RetryAfter;
            var delay = retry?.Delta ?? (retry?.Date - clock.GetUtcNow());
            if (delay > TimeSpan.Zero) retryAfter = delay;
            if (response.StatusCode != expected)
            {
                var rejected = classified && response.StatusCode == HttpStatusCode.BadRequest
                    && await OnlyClassificationErrorsAsync(response.Content, ct);
                return new(new(Failure(response.StatusCode, create, path != IssuePath && path != SearchPath), RetryAfter: retryAfter),
                    ClassificationRejected: rejected);
            }
            if (expected == HttpStatusCode.NoContent) return new(new(HelpdeskTicketOutcome.Linked));
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return new(new(unknown, RetryAfter: retryAfter), await JsonSerializer.DeserializeAsync<T>(stream, Json, ct));
        }
        catch (Exception exception) when (exception is JsonException || ExternalHttpFailureClassifier.TryClassify(exception, ct, out _))
        {
            return new(new(unknown, RetryAfter: retryAfter));
        }
    }

    private static async Task<bool> OnlyClassificationErrorsAsync(HttpContent content, CancellationToken ct)
    {
        try
        {
            await using var stream = await content.ReadAsStreamAsync(ct);
            var rejection = await JsonSerializer.DeserializeAsync<CreationRejection>(stream, Json, ct);
            return rejection is { ErrorMessages.Length: 0, Errors: { Count: > 0 } errors }
                && errors.All(field => (field.Key is "priority" or "components") && !string.IsNullOrWhiteSpace(field.Value));
        }
        catch (JsonException)
        {
            // Un 400 ilegible sigue siendo un rechazo, sin autorización para repetir el alta.
            return false;
        }
    }

    private static HelpdeskTicketOutcome Failure(HttpStatusCode status, bool create, bool existing)
    {
        if (existing && status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return HelpdeskTicketOutcome.Inaccessible;
        if (create && status is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity) return HelpdeskTicketOutcome.Rejected;
        return create && (status == HttpStatusCode.RequestTimeout || (int)status >= 500 || (int)status < 400)
            ? HelpdeskTicketOutcome.Uncertain : HelpdeskTicketOutcome.Unavailable;
    }

    private bool Match(Issue? issue, out HelpdeskTicketTarget target)
    {
        target = default;
        return issue is { Fields: { Project.Key: "SOP", Labels: { } labels } } && IdentityMatches(issue)
            && HelpdeskTicketTarget.TryFromLabels(labels, Customer, out target);
    }

    private bool IsInstalled(Issue? issue) =>
        issue is { Fields: { Project.Key: "SOP", Labels: { } labels } } && IdentityMatches(issue)
        && labels.Contains(Customer, StringComparer.Ordinal);

    private bool IdentityMatches(Issue issue) =>
        NumericId(issue.Id) && issue.Key is { } key && key.StartsWith("SOP-", StringComparison.Ordinal)
        && NumericId(key[4..]) && (issue.Self == $"{Jira.BaseUrl!.TrimEnd('/')}/{IssuePath}/{issue.Id}"
            || resolvedApi is not null && issue.Self == $"{resolvedApi.AbsoluteUri}{IssuePath}/{issue.Id}");

    private static bool NumericId(string? id) => id is { Length: > 0 and <= 20 } && id[0] != '0' && id.All(char.IsAsciiDigit);

    private static DateTime? Updated(string? timestamp)
    {
        if (timestamp is not { Length: > 5 }) return null;
        // Jira expresa el offset tanto con dos puntos como en la forma -0300.
        if (timestamp[^5] is '+' or '-') timestamp = timestamp.Insert(timestamp.Length - 2, ":");
        if (timestamp.EndsWith('Z')) timestamp = timestamp[..^1] + "+00:00";
        if (timestamp[^6] is not ('+' or '-')) return null;
        return DateTimeOffset.TryParseExact(timestamp, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var value) ? value.UtcDateTime : null;
    }

    private sealed record Reply(HelpdeskTicketResult Failure, Issue? Issue = null, Page? Page = null);
    private sealed record JsonReply<T>(HelpdeskTicketResult Failure, T? Data = null, bool ClassificationRejected = false) where T : class;

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class CreationRejection
    {
        public Dictionary<string, string>? Errors { get; init; }
        public string[] ErrorMessages { get; init; } = [];
    }

    private sealed record Page(Issue[]? Issues, bool? IsLast, string? NextPageToken, int? Total,
        int? StartAt, int? MaxResults, string[]? WarningMessages, string[]? ErrorMessages, Dictionary<string, string>? Errors);
    private sealed record Issue(string? Id, string? Key, string? Self, IssueFields? Fields);
    private sealed record IssueFields(KeyField? Project, string[]? Labels, string? Updated, StatusField? Status, string? Created);
    private sealed record StatusField(KeyField? StatusCategory);
    private sealed record KeyField(string? Key);
}
