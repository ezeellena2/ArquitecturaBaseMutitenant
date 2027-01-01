using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>S2. Las páginas cortas, notas privadas y acuses perdidos se reproducen sin salir del manejador HTTP.</summary>
public sealed partial class JiraTicketClientTests
{
    private const string Ticket = "/rest/api/3/issue/123";
    private const string Comments = Ticket + "/comment?expand=properties&startAt=";
    private const string Changes = Ticket + "/changelog?startAt=";
    private const string FirstComments = Comments + "0&maxResults=100";
    private const string FirstChanges = Changes + "0&maxResults=100";
    private const string Created = "2026-12-21T18:00:00.000+0000";
    private const string Edited = "2026-12-21T19:00:00.000+0000";
    private const string Service = "service-test";

    private static object Comment(string id, string text, string author = "agent-test", string updated = Created) =>
        new
        {
            id,
            created = Created,
            updated,
            author = new { accountId = author },
            body = new
            {
                type = "doc",
                version = 1,
                content = text.Split('\n').Select(line => new
                {
                    type = "paragraph",
                    content = new[] { new { type = "text", text = line } },
                }).ToArray(),
            },
        };

    private static HttpResponseMessage Page(int startAt, int total, params object[] comments) =>
        Json(new { startAt, maxResults = 100, total, comments });

    internal enum Publication { Original, Published, Gap, Recovered }

    internal static async Task<HelpdeskConversationResult> ReadPublicationAsync(HelpdeskDispatch work, Publication phase)
    {
        Assert.NotNull(work.JiraId);
        Assert.Equal("123", work.JiraId);
        var kept = Comment("22", "#cliente Se conserva");
        var removed = Comment("21", "Nota interna", updated: Edited);
        using var scene = Conversation(request => (phase, request.Path) switch
        {
            (Publication.Original, FirstComments) => Page(0, 2, Comment("21", "Nota interna"), kept),
            (Publication.Published, FirstComments) => Page(0, 2, Comment("21", "#cliente Temporal"), kept),
            (_, FirstComments) => Page(0, 3, removed),
            (Publication.Gap, Comments + "1&maxResults=100") => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            (Publication.Recovered, Comments + "1&maxResults=100") => Page(1, 3, kept, Comment("23", "#cliente Siguiente")),
            _ => throw new InvalidOperationException("Página imprevista."),
        }, labels: [Customer, work.Target.OrganizationLabel, work.Target.RequestLabel]);
        var page = await scene.Client.ReadConversationAsync(work.Target, work.JiraId, Ct);
        Assert.Equal(phase != Publication.Gap, page.Complete);
        Assert.Equal(phase == Publication.Gap ? HelpdeskTicketOutcome.Unavailable : HelpdeskTicketOutcome.Linked, page.Outcome);
        return page;
    }

    private static Scene Conversation(Func<Scene, HttpResponseMessage> respond, bool history = false, string[]? labels = null) =>
        new((call, request) =>
        {
            Assert.InRange(call, 1, 20);
            if (request.Method == HttpMethod.Get)
            {
                if (request.Path.StartsWith(Ticket + "?fields=", StringComparison.Ordinal)) return Json(Issue(labels: labels));
                if (request.Path == "/rest/api/3/myself") return Json(new { accountId = Service });
                if (request.Path == "/rest/api/3/project/SOP/statuses")
                    return Json(new[]
                    {
                        new
                        {
                            id = "10016",
                            statuses = new[]
                            {
                                new { id = "2", statusCategory = new { key = "indeterminate" } },
                                new { id = "3", statusCategory = new { key = "done" } },
                            },
                        },
                    });
                if (!history && request.Path == FirstChanges)
                    return Json(new { startAt = 0, total = 0, maxResults = 100, isLast = true, values = Array.Empty<object>() });
            }
            return respond(request);
        });

    [Fact]
    public async Task Short_pages_keep_the_next_public_reply_and_only_the_service_can_acknowledge_a_message()
    {
        var messageId = Guid.NewGuid();
        var header = $"[soporte:{messageId:N}]";
        using var scene = Conversation(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return request.Path switch
            {
                FirstComments => Page(0, 6, Comment("10", "#cliente Ya funciona", updated: Edited), Comment("11", "Nota interna")),
                Comments + "2&maxResults=100" => Page(2, 6, Comment("12", "#cliente Probá de nuevo"),
                    Comment("13", "#cliente Mensaje propio", Service)),
                Comments + "4&maxResults=100" => Page(4, 6, Comment("14", header + "\n#cliente Imitación"),
                    Comment("15", header + "\n#cliente Respuesta", Service)),
                _ => throw new InvalidOperationException("Página imprevista."),
            };
        });

        var result = await scene.Client.ReadConversationAsync(Target, "123", Ct);

        Assert.True(result.Complete);
        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Equal(["10", "12"], result.Comments.Where(c => c.Text is not null).Select(c => c.Id).ToArray());
        var first = Assert.Single(result.Comments, c => c.Id == "10");
        Assert.Equal("Ya funciona", first.Text);
        Assert.True(first.UpdatedAtUtc > first.CreatedAtUtc);
        Assert.Equal("Probá de nuevo", Assert.Single(result.Comments, c => c.Id == "12").Text);
        var receipt = Assert.Single(result.Comments, c => c.MessageId is not null);
        Assert.Equal("15", receipt.Id);
        Assert.Equal(messageId, receipt.MessageId);
        Assert.Null(receipt.Text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(null)]
    public async Task A_gap_never_proves_absence_but_an_explicit_withdrawal_survives(int? returnedOffset)
    {
        using var scene = Conversation(request => request.Path switch
        {
            FirstComments => Page(0, 2, Comment("21", "Ahora es interna", updated: Edited)),
            Comments + "1&maxResults=100" when returnedOffset is null => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            Comments + "1&maxResults=100" => Page(returnedOffset!.Value, 2, Comment("22", "#cliente No confirmar todavía")),
            _ => throw new InvalidOperationException("Página imprevista."),
        });

        var result = await scene.Client.ReadConversationAsync(Target, "123", Ct);

        Assert.False(result.Complete);
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, result.Outcome);
        var withdrawn = Assert.Single(result.Comments, c => c.Id == "21");
        Assert.Null(withdrawn.Text);
        Assert.Null(withdrawn.MessageId);
        Assert.DoesNotContain(result.Comments, c => c.Id == "22");
    }

    internal static async Task CheckJoinPayloadAsync(Guid id, string text)
    {
        var posts = 0;
        using var scene = Conversation(call =>
        {
            Assert.Equal(HttpMethod.Post, call.Method);
            Assert.Equal(Ticket + "/comment", call.Path);
            Assert.Equal(1, ++posts);
            using var actual = JsonDocument.Parse(call.Body);
            Assert.DoesNotContain("[soporte:", actual.RootElement.GetProperty("body").GetRawText(), StringComparison.Ordinal);
            var content = text.Split('\n').Select(line =>
                new { type = "paragraph", content = new[] { new { type = "text", text = line } } }).ToArray();
            var expected = JsonSerializer.SerializeToElement(new
            {
                body = new { type = "doc", version = 1, content },
                properties = new[] { new { key = "helpdesk.join", value = new { messageId = id.ToString("N") } } },
            });
            Assert.True(JsonElement.DeepEquals(expected, actual.RootElement),
                "El comentario no coincide con el conjunto de campos previsto para el contraste.");
            return Json(new { id = "901" }, HttpStatusCode.Created);
        });
        var sent = await scene.Client.JoinCommentAsync(Target, "123", id, text, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, sent.Outcome);
        Assert.Equal(1, posts);
    }

    [Fact]
    public async Task A_lost_comment_reply_can_be_recognized_without_a_second_post()
    {
        var messageId = Guid.NewGuid();
        var posts = 0;
        object? stored = null;
        using var scene = Conversation(request =>
        {
            if (request.Method == HttpMethod.Post && request.Path == Ticket + "/comment")
            {
                Assert.Equal(1, ++posts);
                using var document = JsonDocument.Parse(request.Body);
                var body = document.RootElement.GetProperty("body");
                var lines = body.GetProperty("content").EnumerateArray().Select(paragraph =>
                    string.Concat(paragraph.GetProperty("content").EnumerateArray().Select(node => node.GetProperty("text").GetString()))).ToArray();
                Assert.Equal($"[soporte:{messageId:N}]", lines[0]);
                Assert.Contains("#cliente Respuesta propia", lines);
                stored = new { id = "40", created = Created, updated = Created, author = new { accountId = Service }, body = body.Clone() };
                throw new HttpRequestException("Acuse perdido.");
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(FirstComments, request.Path);
            return stored is null ? Page(0, 0) : Page(0, 1, stored);
        });

        var sent = await scene.Client.CommentAsync(Target, "123", messageId, "#cliente Respuesta propia", Ct);
        Assert.Equal(HelpdeskTicketOutcome.Uncertain, sent.Outcome);
        var read = await scene.Client.ReadConversationAsync(Target, "123", Ct);

        Assert.True(read.Complete);
        var receipt = Assert.Single(read.Comments);
        Assert.Equal(messageId, receipt.MessageId);
        Assert.Null(receipt.Text);
        Assert.Equal(1, posts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_foreign_ticket_prevents_reading_and_posting_comments(bool write)
    {
        using var scene = new Scene((call, request) =>
        {
            Assert.InRange(call, 1, 2);
            Assert.Equal(HttpMethod.Get, request.Method);
            if (request.Path == "/rest/api/3/myself") return Json(new { accountId = Service });
            Assert.StartsWith(Ticket + "?fields=", request.Path);
            var other = new HelpdeskTicketTarget(Guid.NewGuid(), Target.RequestId);
            return Json(Issue(labels: [Customer, other.OrganizationLabel, Target.RequestLabel]));
        });

        var outcome = write
            ? (await scene.Client.CommentAsync(Target, "123", Guid.NewGuid(), "Texto privado", Ct)).Outcome
            : (await scene.Client.ReadConversationAsync(Target, "123", Ct)).Outcome;

        Assert.Equal(HelpdeskTicketOutcome.Inaccessible, outcome);
    }

    [Theory]
    [InlineData("2", true)]
    [InlineData("99", false)]
    public async Task History_detects_a_resolution_and_reopening_even_if_the_final_status_is_open(
        string secondStatus, bool complete)
    {
        using var scene = Conversation(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return request.Path switch
            {
                FirstComments => Page(0, 0),
                FirstChanges => ChangePage(0, "51", Created, "2", "3"),
                Changes + "1&maxResults=100" => ChangePage(1, "52", Edited, "3", secondStatus),
                _ => throw new InvalidOperationException("Página imprevista."),
            };
        }, history: true);

        var read = await scene.Client.ReadConversationAsync(Target, "123", Ct);

        Assert.Equal(complete, read.Complete);
        if (!complete)
        {
            Assert.Equal(HelpdeskTicketOutcome.Unavailable, read.Outcome);
            Assert.Empty(read.History);
            return;
        }
        Assert.Equal(["51", "52"], read.History.Select(change => change.Id).ToArray());
        Assert.Equal([HelpdeskRequestStatus.Resolved, HelpdeskRequestStatus.InProgress],
            read.History.Select(change => change.Status).ToArray());
        Assert.True(read.History[0].OccurredAtUtc < read.History[1].OccurredAtUtc);

        static HttpResponseMessage ChangePage(int startAt, string id, string created, string from, string to) =>
            Json(new
            {
                startAt,
                total = 2,
                maxResults = 100,
                isLast = startAt == 1,
                values = new[] { new { id, created, items = new[] { new { fieldId = "status", from, to } } } },
            });
    }

    [Fact]
    public async Task Reopening_a_resolved_ticket_twice_only_posts_the_open_transition_once()
    {
        var messageId = Guid.NewGuid();
        var posts = 0;
        using var scene = new Scene((call, request) =>
        {
            Assert.InRange(call, 1, 8);
            if (request.Method == HttpMethod.Get && request.Path.StartsWith(Ticket + "?fields=", StringComparison.Ordinal))
                return Json(Issue(category: posts == 0 ? "done" : "indeterminate"));
            Assert.Equal(Ticket + "/transitions", request.Path);
            if (request.Method == HttpMethod.Get)
                return Json(new
                {
                    transitions = new[]
                    {
                        new { id = "1", to = new { statusCategory = new { key = "done" } } },
                        new { id = "2", to = new { statusCategory = new { key = "indeterminate" } } },
                    },
                });
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(1, ++posts);
            using var body = JsonDocument.Parse(request.Body);
            Assert.Equal("2", body.RootElement.GetProperty("transition").GetProperty("id").GetString());
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var first = await scene.Client.ReopenAsync(Target, "123", messageId, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, first.Outcome);
        Assert.Equal(1, posts);
        var second = await scene.Client.ReopenAsync(Target, "123", messageId, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, second.Outcome);
        Assert.Equal(1, posts);
    }
}
