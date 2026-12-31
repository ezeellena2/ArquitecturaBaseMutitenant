using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Una adhesión se reconoce por una propiedad del comentario de la cuenta técnica, nunca por texto visible.</summary>
public sealed partial class JiraTicketClientTests
{
    [Fact]
    public async Task Lost_join_response_is_recovered_from_the_service_property_on_a_later_page()
    {
        var id = Guid.NewGuid();
        var posts = 0;
        var legacy = $"[soporte:{id:N}]";
        JsonElement body = default;
        JsonElement properties = default;
        using var scene = Conversation(call =>
        {
            if (call.Method == HttpMethod.Post)
            {
                Assert.Equal(Ticket + "/comment", call.Path);
                Assert.Equal(1, ++posts);
                using var payload = JsonDocument.Parse(call.Body);
                body = payload.RootElement.GetProperty("body").Clone();
                properties = payload.RootElement.GetProperty("properties").Clone();
                var property = Assert.Single(properties.EnumerateArray());
                Assert.Equal("helpdesk.join", property.GetProperty("key").GetString());
                Assert.Equal(id.ToString("N"), property.GetProperty("value").GetProperty("messageId").GetString());
                throw new HttpRequestException("Acuse perdido.");
            }
            Assert.Equal(HttpMethod.Get, call.Method);
            return call.Path switch
            {
                FirstComments => Page(0, 3, Comment("41", legacy, Service), WithProperty("42", "agent-test", body, properties)),
                Comments + "2&maxResults=100" => Page(2, 3, WithProperty("43", Service, body, properties)),
                _ => throw new InvalidOperationException("Página imprevista."),
            };
        });

        var sent = await scene.Client.JoinCommentAsync(Target, "123", id, "También me pasa.\nNo puedo guardar.", Ct);
        Assert.Equal(HelpdeskTicketOutcome.Uncertain, sent.Outcome);
        var read = await scene.Client.ReadConversationAsync(Target, "123", Ct);
        Assert.True(read.Complete);
        var receipt = Assert.Single(read.Comments, item => item.JoinReceipt);
        Assert.Equal("43", receipt.Id);
        Assert.Equal(id, receipt.MessageId);
        Assert.Null(receipt.Text);
        var regular = Assert.Single(read.Comments, item => item.Id == "41");
        Assert.Equal(id, regular.MessageId);
        Assert.False(regular.JoinReceipt);
        Assert.Null(Assert.Single(read.Comments, item => item.Id == "42").MessageId);
        Assert.Equal(1, posts);
    }

    [Theory]
    [InlineData("invalid", false)]
    [InlineData("00000000000000000000000000000000", false)]
    [InlineData("885ddf2b887e45c69bf7fd3223f9226b", true)]
    public async Task Invalid_or_repeated_join_properties_cannot_acknowledge_the_message(string messageId, bool duplicate)
    {
        var property = new { key = "helpdesk.join", value = new { messageId } };
        var properties = duplicate ? new[] { property, property } : new[] { property };
        var body = JsonSerializer.SerializeToElement(Comment("40", "También me pasa.")).GetProperty("body");
        using var scene = Conversation(call =>
        {
            Assert.Equal(FirstComments, call.Path);
            return Page(0, 1, WithProperty("40", Service, body, properties));
        });

        var read = await scene.Client.ReadConversationAsync(Target, "123", Ct);
        Assert.False(read.Complete);
        Assert.Empty(read.Comments);
    }

    private static object WithProperty(string id, string accountId, JsonElement body, object properties) =>
        new { id, created = Created, updated = Created, author = new { accountId }, body, properties };
}
