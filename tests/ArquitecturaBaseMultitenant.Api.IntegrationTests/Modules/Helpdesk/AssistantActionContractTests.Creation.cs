using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed partial class AssistantActionContractTests
{
    private const string HelpdeskCreate = "helpdesk.create@2";
    private const string ProblemTitle = "La planilla exportada está vacía";
    private const string Explanation = "En Reportes, al exportar faltan los importes.";

    [Fact]
    public async Task Helpdesk_proposal_is_read_only_until_the_button_and_two_clicks_have_one_receipt()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Asistente");
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);

        async Task<AssistantActionToolData> Propose(string visibility, bool attachments, string detail = Explanation)
        {
            using var scope = host.Services.CreateScope();
            var services = scope.ServiceProvider;
            var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
            Assert.True(prepared.IsSuccess);
            using var active = services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value);
            var values = new Dictionary<string, object>
            {
                ["type"] = "Problem",
                ["title"] = ProblemTitle,
                ["description"] = detail,
                ["visibility"] = visibility,
                ["attachments"] = attachments,
            };
            var arguments = JsonSerializer.SerializeToElement(new
            {
                action = HelpdeskCreate,
                values = values.Select(pair => new { field = pair.Key, value = pair.Value }).ToArray(),
            });
            var result = await services.GetRequiredService<ICapabilityReadOnlyScope>().RunAsync((IServiceProvider provider, CancellationToken ct) =>
                Builder(provider).ExecuteAsync(AssistantActionTools.ProposeKey, arguments, Turn(provider, false), false, ct), Ct);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            return Assert.IsType<AssistantActionToolData>(result.Value.Action);
        }

        var accepted = await Propose("Shared", false);
        Assert.Equal(AssistantActionToolData.Accepted, accepted.Outcome);
        Assert.False(accepted.Resolution!.NeedsScreen);
        Assert.True((await Propose("Private", false)).Resolution!.NeedsScreen);
        Assert.True((await Propose("Shared", true)).Resolution!.NeedsScreen);
        Assert.True((await Propose("Shared", false, new string('x', AssistantActionLimits.TextLength + 1))).Resolution!.NeedsScreen);
        Assert.NotEqual(AssistantActionToolData.Accepted, (await Propose("Unknown", false)).Outcome);
        var old = await HelpdeskCardAsync(tenant, owner.UserId, accepted, obsolete: true);
        await AssertStateAsync(client, old, "unavailable", "version");
        using var denied = await client.PostAsJsonAsync(old + "/attempts", new { }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        var path = await HelpdeskCardAsync(tenant, owner.UserId, accepted);
        using var card = await ReadAsync(client, path);
        Assert.Equal("chat", card.RootElement.GetProperty("confirmIn").GetString());
        var key = await AttemptAsync(client, path);
        Assert.Equal(key, await AttemptAsync(client, path));
        var id = await ConfirmHelpdeskAsync(client, key);
        Assert.Equal(id, await ConfirmHelpdeskAsync(client, key));
        await AssertStateAsync(client, path, "applied", null);

        var similar = await Propose("Shared", false);
        Assert.True(similar.Resolution!.NeedsScreen);
        using var warning = await ReadAsync(client, await HelpdeskCardAsync(tenant, owner.UserId, similar));
        Assert.Equal("screen", warning.RootElement.GetProperty("confirmIn").GetString());
        Assert.False(string.IsNullOrWhiteSpace(warning.RootElement.GetProperty("effect").GetString()));
    }

    private async Task<string> HelpdeskCardAsync(Guid tenant, Guid owner, AssistantActionToolData accepted, bool obsolete = false)
    {
        var resolution = accepted.Resolution!;
        var conversation = await AssistantTestData.ConversationAsync(factory, tenant, owner, Access.Business);
        var turn = AssistantTurn.Create(conversation.Id, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var membership = Assert.Single(resolution.References);
        var seal = new AssistantProposalSeal(turn.Id, resolution.Action.Key, null, null, resolution.NeedsScreen,
            obsolete ? [membership with { Id = Guid.NewGuid() }] : resolution.References);
        var proposal = await AssistantTestData.ProposalAsync(factory, tenant, conversation.Id, owner,
            resolution.Action.Id, resolution.Action.Version, new AssistantProposalValues(accepted.WrittenTarget, resolution.Values),
            null, null, resolution.SubjectUserIds, seal: seal);
        turn.Bind(Guid.NewGuid(), proposal.MessageId, Guid.NewGuid());
        turn.OfferActions([HelpdeskCreate]);
        turn.Finish(nameof(AssistantTurnStatus.Complete));
        await FormFolderTestData.SaveAsync(factory, tenant, turn);
        return Root + proposal.Id;
    }

    private static async Task<Guid> ConfirmHelpdeskAsync(HttpClient client, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/organization/helpdesk/requests");
        request.Headers.Add("Idempotency-Key", key);
        request.Content = new MultipartFormDataContent
        {
            { new StringContent("Problem"), "type" },
            { new StringContent("Shared"), "visibility" },
            { new StringContent(ProblemTitle), "title" },
            { new StringContent(Explanation), "description" },
        };
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return receipt.RootElement.GetProperty("id").GetGuid();
    }
}
