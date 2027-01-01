using System.Globalization;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B14. Solo una respuesta completa del sitio y el pedido correctos permite elegir o reanudar.</summary>
public sealed partial class JiraTicketClientTests
{
    [Fact]
    public async Task Intervention_uses_all_three_labels_and_returns_only_verified_references_and_creation_times()
    {
        using var scene = new Scene(_ => Json(new
        {
            issues = new[] { Candidate(), Candidate("124", "SOP-5", created: "2026-12-21T15:00:00.000-0300") },
            isLast = true,
            total = 2,
        }));

        var matches = await scene.Client.FindMatchesAsync(Target, Ct);

        Assert.Equal(1, scene.Calls);
        Assert.Equal(HttpMethod.Post, scene.Method);
        Assert.Equal("/rest/api/3/search/jql", scene.Path);
        using var body = JsonDocument.Parse(scene.Body);
        var jql = body.RootElement.GetProperty("jql").GetString();
        Assert.Contains("project = SOP", jql);
        foreach (var label in Labels) Assert.Contains(label, jql);
        Assert.Equal(new[] { "project", "labels", "created" }, body.RootElement.GetProperty("fields").Deserialize<string[]>());
        var utc = new DateTime(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc);
        Assert.NotNull(matches);
        Assert.Collection(matches,
            item => Assert.Equal(new HelpdeskInterventionMatch("123", "SOP-4", utc), item),
            item => Assert.Equal(new HelpdeskInterventionMatch("124", "SOP-5", utc), item));
        Assert.All(matches, item => Assert.Equal(DateTimeKind.Utc, item.CreatedAtUtc.Kind));
    }

    [Fact]
    public async Task Intervention_accepts_one_full_page_and_rejects_an_oversized_selection_without_truncating_it()
    {
        using var scene = new Scene(call =>
        {
            var issues = Enumerable.Range(1, call == 1 ? 100 : 101)
                .Select(i => i.ToString(CultureInfo.InvariantCulture))
                .Select(id => Candidate(id, $"SOP-{id}")).ToArray();
            return Json(new { issues, isLast = true, total = issues.Length });
        });

        var matches = await scene.Client.FindMatchesAsync(Target, Ct);
        Assert.NotNull(matches);
        Assert.Equal(100, matches.Count);
        using var body = JsonDocument.Parse(scene.Body);
        Assert.Equal(100, body.RootElement.GetProperty("maxResults").GetInt32());
        Assert.Null(await scene.Client.FindMatchesAsync(Target, Ct));
        Assert.Equal(2, scene.Calls);
    }

    [Fact]
    public async Task One_foreign_invalid_or_repeated_candidate_rejects_the_entire_selection()
    {
        object?[] invalid =
        [
            null,
            Candidate("123", "SOP-5"),
            Candidate("124", "SOP-4"),
            Candidate("0124", "SOP-5"),
            Candidate("124", "OTHER-5"),
            Candidate("124", "SOP-5", self: "https://otro.example.test/rest/api/3/issue/124"),
            Candidate("124", "SOP-5", project: "OTHER"),
            Candidate("124", "SOP-5", labels: ["cliente-otro", Target.OrganizationLabel, Target.RequestLabel]),
            Candidate("124", "SOP-5", labels: [Customer, $"org-{Guid.CreateVersion7():N}", Target.RequestLabel]),
            Candidate("124", "SOP-5", labels: [Customer, Target.OrganizationLabel, $"pedido-{Guid.CreateVersion7():N}"]),
            Candidate("124", "SOP-5", labels: [.. Labels, Customer]),
            Candidate("124", "SOP-5", created: "2026-12-21T18:00:00"),
            Candidate("124", "SOP-5", created: null),
        ];
        foreach (var item in invalid)
        {
            using var scene = new Scene(_ => Json(new { issues = new[] { Candidate(), item }, isLast = true }));
            Assert.Null(await scene.Client.FindMatchesAsync(Target, Ct));
        }
    }

    [Fact]
    public async Task Intervention_distinguishes_proven_absence_from_partial_or_denied_searches()
    {
        using var scene = new Scene(SearchResponse);
        Assert.Null(await scene.Client.FindMatchesAsync(default, Ct));
        Assert.Equal(0, scene.Calls);
        var missing = await scene.Client.FindMatchesAsync(Target, Ct);
        Assert.NotNull(missing);
        Assert.Empty(missing);
        for (var i = 0; i < 10; i++) Assert.Null(await scene.Client.FindMatchesAsync(Target, Ct));
        Assert.Equal(11, scene.Calls);
    }

    [Theory]
    [InlineData(1, HelpdeskTicketOutcome.Missing)]
    [InlineData(6, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(7, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(8, HelpdeskTicketOutcome.Unavailable)]
    [InlineData(9, HelpdeskTicketOutcome.Unavailable)]
    public async Task Delivery_only_accepts_a_reliable_empty_search_as_missing(int scenario, HelpdeskTicketOutcome expected)
    {
        using var scene = new Scene(_ => SearchResponse(scenario));
        var result = await scene.Client.FindAsync(Target, Ct);
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(1, scene.Calls);
    }

    private static HttpResponseMessage SearchResponse(int scenario)
    {
        var empty = Array.Empty<object>();
        return scenario switch
        {
            1 => Json(new { issues = empty, isLast = true }),
            2 => Json(new { issues = empty }),
            3 => Json(new { issues = empty, isLast = true, total = 1 }),
            4 => Json(new { issues = empty, isLast = true, nextPageToken = "more" }),
            5 => Json(new { issues = new[] { Candidate() }, isLast = false }),
            6 => Json(new { issues = empty, isLast = true, warningMessages = new[] { "Sin acceso" } }),
            7 => Json(new { issues = empty, isLast = true, errors = new { project = "Sin permiso" } }),
            8 => Json(new { issues = empty, isLast = true, startAt = 2 }),
            9 => Json(new { issues = empty, isLast = true, maxResults = 0 }),
            10 => new HttpResponseMessage(HttpStatusCode.Forbidden),
            _ => throw new HttpRequestException("Corte"),
        };
    }

    private static object Candidate(string id = "123", string key = "SOP-4", string? self = null, string project = "SOP",
        string[]? labels = null, string? created = Created) => new
        {
            id,
            key,
            self = self ?? $"{Site}/rest/api/3/issue/{id}",
            fields = new { project = new { key = project }, labels = labels ?? Labels, created, summary = "Privado" },
        };
}
