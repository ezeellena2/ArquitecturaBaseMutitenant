using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Lo que trae un proyecto administrado por el equipo: otras columnas y comentarios con formato.</summary>
public sealed partial class JiraTicketClientTests
{
    [Theory]
    [InlineData("done:1:Listo,indeterminate:2:En curso,indeterminate:3:En revisión", "2")]
    [InlineData("new:1:Por hacer,indeterminate:2:En curso,done:3:Listo", "2")]
    [InlineData("new:1:Por hacer,new:4:Priorizado,done:3:Listo", "1")]
    [InlineData("done:3:Listo", null)]
    public async Task Reopening_works_with_several_open_columns_or_without_one_in_progress(string board, string? expected)
    {
        string? sent = null;
        using var scene = new Scene((_, request) =>
        {
            if (request.Path.StartsWith(Ticket + "?fields=", StringComparison.Ordinal)) return Json(Issue(category: "done"));
            Assert.Equal(Ticket + "/transitions", request.Path);
            if (request.Method == HttpMethod.Get)
                return Json(new
                {
                    transitions = board.Split(',').Select(item => item.Split(':'))
                        .Select(item => new { id = item[1], name = item[2], to = new { statusCategory = new { key = item[0] } } }).ToArray(),
                });
            Assert.Null(sent);
            using var body = JsonDocument.Parse(request.Body);
            sent = body.RootElement.GetProperty("transition").GetProperty("id").GetString();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        var result = await scene.Client.ReopenAsync(Target, "123", Guid.NewGuid(), Ct);

        Assert.Equal(expected is null ? HelpdeskTicketOutcome.Rejected : HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Equal(expected, sent);
    }

    [Fact]
    public async Task A_transition_accepted_without_its_reply_is_not_repeated()
    {
        var posts = 0;
        using var scene = new Scene((_, request) =>
        {
            if (request.Path.StartsWith(Ticket + "?fields=", StringComparison.Ordinal))
                return Json(Issue(category: posts == 0 ? "done" : "indeterminate"));
            if (request.Method == HttpMethod.Get)
                return Json(new { transitions = new[] { new { id = "2", name = "En curso", to = new { statusCategory = new { key = "indeterminate" } } } } });
            posts++;
            return new HttpResponseMessage(HttpStatusCode.BadGateway);
        });

        Assert.Equal(HelpdeskTicketOutcome.Uncertain, (await scene.Client.ReopenAsync(Target, "123", Guid.NewGuid(), Ct)).Outcome);
        Assert.Equal(HelpdeskTicketOutcome.Linked, (await scene.Client.ReopenAsync(Target, "123", Guid.NewGuid(), Ct)).Outcome);
        Assert.Equal(1, posts);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, HelpdeskTicketOutcome.Inaccessible)]
    [InlineData(HttpStatusCode.NotFound, HelpdeskTicketOutcome.Inaccessible)]
    [InlineData(HttpStatusCode.Conflict, HelpdeskTicketOutcome.Unavailable)]
    public async Task A_denied_move_or_comment_is_told_apart_from_a_passing_conflict(HttpStatusCode status, HelpdeskTicketOutcome expected)
    {
        using var scene = new Scene((_, request) => request.Method == HttpMethod.Post ? new HttpResponseMessage(status)
            : request.Path == Ticket + "/transitions"
                ? Json(new { transitions = new[] { new { id = "2", to = new { statusCategory = new { key = "indeterminate" } } } } })
                : Json(Issue(category: "done")));

        Assert.Equal(expected, (await scene.Client.ReopenAsync(Target, "123", Guid.NewGuid(), Ct)).Outcome);
        Assert.Equal(expected, (await scene.Client.CommentAsync(Target, "123", Guid.NewGuid(), "Respuesta", Ct)).Outcome);
        Assert.Equal(expected, (await scene.Client.JoinCommentAsync(Target, "123", Guid.NewGuid(), "Me sumo", Ct)).Outcome);
    }

    [Fact]
    public async Task Formatted_comments_keep_the_conversation_complete_and_only_the_marked_text_is_published()
    {
        var mention = new { type = "mention", attrs = new { id = "1", text = "@Ana" } };
        var image = new { type = "mediaSingle", content = new[] { new { type = "media", attrs = new { id = "x" } } } };
        using var scene = Conversation(request => request.Path == FirstComments
            ? Page(0, 5,
                Rich("31", Paragraph(mention, Text(" mirá esto")), image),
                Rich("32", Paragraph(Text("#cliente Hola "), mention, Text(":")), new
                {
                    type = "bulletList",
                    content = new[] { "Salí", "Volvé a entrar" }.Select(line =>
                        new { type = "listItem", content = new[] { Paragraph(Text(line)) } }).ToArray(),
                }, Paragraph(new { type = "inlineCard", attrs = new { url = "https://ayuda.example.test" } })),
                Rich("33", image), Rich("34"), Written("35", Service, Paragraph(mention, Text(" #cliente nota de la cuenta técnica")), image))
            : throw new InvalidOperationException("Página imprevista."));

        var result = await scene.Client.ReadConversationAsync(Target, "123", Ct);

        Assert.True(result.Complete);
        Assert.Equal(["31", "32", "33", "34"], result.Comments.Select(comment => comment.Id).ToArray());
        Assert.Equal("Hola @Ana:\nSalí\nVolvé a entrar\nhttps://ayuda.example.test",
            Assert.Single(result.Comments, comment => comment.Text is not null).Text);

        static object Text(string text) => new { type = "text", text };
        static object Paragraph(params object[] content) => new { type = "paragraph", content };
        static object Rich(string id, params object[] content) => Written(id, "agent-test", content);
        static object Written(string id, string author, params object[] content) => new
        {
            id,
            created = Created,
            updated = Created,
            author = new { accountId = author },
            body = new { type = "doc", version = 1, content },
        };
    }
}
