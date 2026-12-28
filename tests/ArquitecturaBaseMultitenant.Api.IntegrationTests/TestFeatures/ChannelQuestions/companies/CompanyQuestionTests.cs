using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>La selección de empresa le corresponde a quien hizo la pregunta, aunque el modelo quiera seguir solo.</summary>
public sealed class CompanyQuestionTests
{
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
