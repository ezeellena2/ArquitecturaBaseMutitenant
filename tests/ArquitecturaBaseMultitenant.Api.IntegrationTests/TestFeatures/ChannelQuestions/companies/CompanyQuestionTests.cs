using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>La selección de empresa le corresponde a quien hizo la pregunta, aunque el modelo quiera seguir solo.</summary>
public sealed class CompanyQuestionTests
{
    [Fact]
    public async Task Selecting_either_namesake_runs_only_its_original_query_and_rejects_a_stale_offer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        var a = await OrganizationJourney.CreateCompanyAsync(session.Client, "Centro", ct);
        var b = await OrganizationJourney.CreateCompanyAsync(session.Client, "Centro", ct);
        var chat = await session.ConversationAsync();
        session.Provider.Release();
        var offered = await session.AskAsync(chat.Id, "org_company_members", new() { ["page"] = 1, ["pageSize"] = 10 });
        var reply = offered.Data.GetProperty("message");
        var choices = reply.GetProperty("choices").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid(), item => item.GetProperty("label").GetString());
        Assert.NotEqual(choices[a], choices[b]);
        var question = reply.GetProperty("id").GetGuid();
        await session.AskAsync(chat.Id, "org_company", []);
        session.Provider.ToolKey = null;
        foreach (var id in new[] { b, a })
        {
            using var response = await ChooseAsync(chat.Id, question, id);
            using var stream = await AssistantSseTestReader.OpenAsync(response, ct);
            var terminal = await stream.TerminalAsync(ct);
            Assert.True(terminal.Event == "done", terminal.Data.GetRawText());
            var last = session.Provider.Requests.Last();
            Assert.Empty(last.Tools);
            var call = Assert.Single(last.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
            Assert.Equal("org_company_members", call.Name);
            Assert.Equal(id.ToString("D"), call.Arguments!["companyId"]?.ToString());
            Assert.Equal("10", call.Arguments["pageSize"]?.ToString());
        }

        var history = await session.Client.GetFromJsonAsync<JsonElement>(session.Path + $"/conversations/{chat.Id:D}", ct);
        var selected = history.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Where(row => row.TryGetProperty("isChoice", out var choice) && choice.GetBoolean())
            .Select(row => row.GetProperty("text").GetString()).ToArray();
        Assert.Equal(2, selected.Length);
        Assert.Contains(choices[a], selected);
        Assert.Contains(choices[b], selected);
        var calls = session.Provider.Requests.Count;
        var other = await session.ConversationAsync();
        using var foreign = await ChooseAsync(other.Id, question, b);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        using var fabricated = await ChooseAsync(chat.Id, question, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, fabricated.StatusCode);
        var current = await session.Client.GetFromJsonAsync<JsonElement>($"/api/companies/{a:D}", ct);
        using var disabled = await session.Client.PutAsJsonAsync($"/api/companies/{a:D}/status",
            new { status = "Inactive", version = current.GetProperty("version").GetUInt32() }, ct);
        Assert.True(disabled.IsSuccessStatusCode);
        using var revoked = await ChooseAsync(chat.Id, question, a);
        Assert.Equal(HttpStatusCode.BadRequest, revoked.StatusCode);
        Assert.Equal(calls, session.Provider.Requests.Count);

        async Task<HttpResponseMessage> ChooseAsync(Guid conversation, Guid messageId, Guid choiceId)
        {
            var version = (await session.HistoryAsync(conversation, ct))!.Conversation.Version;
            using var request = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + $"/conversations/{conversation:D}/messages",
                JsonSerializer.Serialize(new
                {
                    text = choiceId == b ? null : "Otra",
                    conversationVersion = version,
                    attachmentIds = Array.Empty<Guid>(),
                    choice = new { messageId, choiceId }
                }), Guid.NewGuid());
            return await session.OpenStreamAsync(request, ct);
        }
    }

    [Fact]
    public async Task Multiple_companies_stop_the_turn_with_a_fixed_question_and_the_authorized_choices()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        var north = await OrganizationJourney.CreateCompanyAsync(session.Client, "Delta Norte", ct);
        var south = await OrganizationJourney.CreateCompanyAsync(session.Client, "Delta Sur", ct);
        var chat = await session.ConversationAsync();
        session.Provider.ToolKey = "org_company_members";
        session.Provider.Release();
        session.Provider.ToolArguments = new() { ["page"] = 1, ["pageSize"] = 10 };
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + $"/conversations/{chat.Id:D}/messages",
            AssistantTurnTestSession.Body(chat, "¿Cuánta gente hay en mi empresa?"), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(request, ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, ct);
        var terminal = await stream.TerminalAsync(ct);
        Assert.True(terminal.Event == "done", terminal.Data.GetRawText());
        var reply = terminal.Data.GetProperty("message");
        Assert.Equal("¿De cuál?", reply.GetProperty("text").GetString());
        var choices = reply.GetProperty("choices").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid(), item => item.GetProperty("label").GetString());
        Assert.Equal("Delta Norte", choices[north]);
        Assert.Equal("Delta Sur", choices[south]);
        Assert.Single(session.Provider.Requests);
    }
}
