using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("También me pasa al guardar")]
    public async Task Another_copy_recovers_the_join_receipt_without_posting_twice(string? note)
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        await using var web = jira.Start(database, worker: false, joins: true);
        using var owner = Client(web);
        using var member = Client(web);
        var ticket = await new HelpdeskJoinTests(database).PrepareAsync(web, owner, member);
        var key = new RequestKey(ticket.Tenant, ticket.Id);
        var version = await HelpdeskJoinTests.JoinVersionAsync(member, ticket);
        using var accepted = await HelpdeskJoinTests.JoinAsync(member, ticket, version, text: note);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var message = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = message.GetProperty("id").GetGuid();
        var text = Assert.IsType<string>(message.GetProperty("text").GetString());
        var suffix = note is null ? string.Empty : "\n" + note;
        Assert.Contains(text, new[] { "A mí también me pasa." + suffix, "This happens to me too." + suffix });
        Assert.Equal("Pending", message.GetProperty("deliveryState").GetString());
        jira.ExpectJoin(new(ticket.Tenant, ticket.Id), id, text);

        // El primer consumidor publica la adhesión y queda sin acuse. Solo el turno diferido puede recuperarla.
        Guid retryId;
        await using (var first = jira.Start(database, worker: true, joins: true))
        {
            await WaitForRequestAsync(first, key, (_, row) => jira.Posts == 1 &&
                row is { IsJoin: true, DeliveryState: HelpdeskDeliveryState.Uncertain, CommentId: null });
            retryId = await PublishedHelpdeskEventAsync(database, ticket.Tenant, Ct, deferred: true);
        }

        // La suscripción comienza después del envío para no confundir el alta con la confirmación del mensaje.
        using var stream = await LiveNoticesMultiCopyTests.OpenAsync(member);
        using var events = await LiveNoticesMultiCopyTests.ReaderAsync(stream);
        jira.RevealReceipt();
        await using var second = jira.Start(database, worker: true, joins: true);
        await WaitForRequestAsync(second, key, (row, reply) => IsLinked(row, reply)
            && reply is { IsJoin: true, DeliveryState: HelpdeskDeliveryState.Delivered, CommentId: "901" });
        await WaitForCompletedTurnAsync(database, ticket.Tenant, retryId);
        Assert.Equal(1, jira.Posts);
        Assert.Equal(0, jira.Creates);
        await HelpdeskJoinTests.AssertCountsAsync(web.Services, ticket, followers: 1, comments: 1);
        await HelpdeskJoinTests.AssertLocalIdentityAsync(web.Services, ticket, id);

        Assert.Equal("event: notice", await LiveNoticesMultiCopyTests.LineAsync(events));
        using var notice = await LiveNoticesMultiCopyTests.DataAsync(events);
        Assert.Equal("helpdesk", notice.RootElement.GetProperty("topic").GetString());
        Assert.Equal(ticket.Id, notice.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(["id", "topic"], notice.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
        var detail = await member.GetFromJsonAsync<JsonElement>(ticket.Path, Ct);
        Assert.False(detail.GetProperty("can").GetProperty("join").GetBoolean());
        Assert.True(detail.GetProperty("can").GetProperty("reply").GetBoolean());
        var thread = await member.GetFromJsonAsync<JsonElement>(ticket.Path + "/messages", Ct);
        var delivered = Assert.Single(thread.GetProperty("items").EnumerateArray());
        Assert.Equal(id, delivered.GetProperty("id").GetGuid());
        Assert.Equal(text, delivered.GetProperty("text").GetString());
        Assert.Equal("Delivered", delivered.GetProperty("deliveryState").GetString());
    }
}
