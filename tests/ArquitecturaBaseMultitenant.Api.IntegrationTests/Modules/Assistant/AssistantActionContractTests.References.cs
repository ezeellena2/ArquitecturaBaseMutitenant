using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Una propuesta deja de servir si cambia el dato nombrado aunque siga en la misma carpeta o conserve sus valores.</summary>
public sealed partial class AssistantActionContractTests
{
    private const string PersonalValues = "formpersondata.values.edit@1";

    [Theory]
    [InlineData("formcatalogs.folders.assign@1")]
    [InlineData("forms.folders.assign@1")]
    [InlineData("formfolders.forms.assign@1")]
    [InlineData(PersonalValues)]
    public async Task Renaming_a_reference_without_changing_membership_or_values_invalidates_review_and_attempts(string action)
    {
        var scenario = await Scenarios.Single(source => source.Actions.Contains(action)).PrepareAsync(factory, action, Ct);
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: action == PersonalValues);
        var path = Root + proposal.Id.ToString("D");
        await AssertStateAsync(client, path, "new", null);
        Assert.True(Guid.TryParse(await AttemptAsync(client, path), out _));

        // Actualizar solo la fila nombrada para aislar su versión de la revisión de pertenencia o de valores.
        const string renamed = "Nombre posterior";
        var affected = await FormFolderTestData.InTenantAsync(factory, scenario.TenantId, db => action switch
        {
            PersonalValues => db.Set<FormPersonDataDefinition>().Where(row => row.Key == "legajo")
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, renamed), Ct),
            "formcatalogs.folders.assign@1" => db.Set<FormCatalog>().Where(row => row.Id == proposal.TargetId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, renamed), Ct),
            _ => db.Set<FormDefinition>().Where(row => row.TenantId == scenario.TenantId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, renamed), Ct),
        });
        Assert.Equal(1, affected);
        await AssertObsoleteAsync(client, path);
        Assert.Equal("unavailable", await HistoryStateAsync(actor, proposal));
    }

    [Fact]
    public async Task The_first_person_values_stay_new_in_the_next_turn_until_a_row_is_saved()
    {
        var scenario = await new FormPersonDataActionScenarios().PrepareAsync(factory, PersonalValues, Ct);
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: false);
        Assert.Null(proposal.BaseVersion);
        var path = Root + proposal.Id.ToString("D");
        await AssertStateAsync(client, path, "new", null);
        Assert.True(Guid.TryParse(await AttemptAsync(client, path), out _));
        Assert.Equal("new", await HistoryStateAsync(actor, proposal));
        var accepted = await ProposeAsync(actor, Arguments(PersonalValues, scenario.Valid));
        var review = await ReviewAsync(actor, accepted.Resolution!);
        Assert.Equal(0u, review.Target!.Version);
        using var saved = await scenario.SaveAsync(client, review, null, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        await AssertObsoleteAsync(client, path);
        Assert.Equal("unavailable", await HistoryStateAsync(actor, proposal));
    }

    private async Task<(ExecutionActor Actor, AssistantProposal Proposal)> SealedProposalAsync(AssistantActionScenario scenario, bool existing)
    {
        await AssistantTestData.EnableAsync(factory, scenario.TenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(scenario.Client, "/api/organization/assistant/notice");
        var actor = await AssistantExecutionActorTests.CaptureAsync(scenario.Client);
        var input = Arguments(scenario.Action, scenario.Valid);
        var accepted = await ProposeAsync(actor, input);
        Assert.Equal(AssistantActionToolData.Accepted, accepted.Outcome);
        if (existing)
        {
            using var saved = await scenario.SaveAsync(scenario.Client, await ReviewAsync(actor, accepted.Resolution!), null, Ct);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
            accepted = await ProposeAsync(actor, input);
            Assert.NotNull(accepted.Resolution!.BaseVersion);
        }
        var resolution = accepted.Resolution!;
        var owner = scenario.Requester.UserId;
        var conversation = await AssistantTestData.ConversationAsync(factory, scenario.TenantId, owner, Access.Business);
        var turn = AssistantTurn.Create(conversation.Id, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var seal = new AssistantProposalSeal(turn.Id, resolution.Action.Key, resolution.TargetId, resolution.BaseVersion,
            resolution.NeedsScreen, resolution.References);
        var proposal = await AssistantTestData.ProposalAsync(factory, scenario.TenantId, conversation.Id, owner,
            resolution.Action.Id, resolution.Action.Version, new AssistantProposalValues(accepted.WrittenTarget, resolution.Values),
            resolution.TargetId, resolution.BaseVersion, resolution.SubjectUserIds, seal: seal);
        turn.Bind(Guid.NewGuid(), proposal.MessageId, Guid.NewGuid());
        turn.OfferActions([scenario.Action]);
        turn.Finish(nameof(AssistantTurnStatus.Complete));
        await FormFolderTestData.SaveAsync(factory, scenario.TenantId, turn);
        return (actor, proposal);
    }

    private async Task<string?> HistoryStateAsync(ExecutionActor actor, AssistantProposal proposal)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var current = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        using var active = services.GetRequiredService<IExecutionActorScope>().Enter(current.Value);
        var history = await services.GetRequiredService<AssistantProposalHistoryBuilder>()
            .HistoryAsync(proposal.OwnerUserId, Access.Business, proposal.ConversationId, [proposal.MessageId], Ct);
        using var entry = JsonDocument.Parse(history[proposal.MessageId]);
        return entry.RootElement.GetProperty("state").GetString();
    }

    private static async Task AssertObsoleteAsync(HttpClient client, string path)
    {
        using var shown = await ReadAsync(client, path);
        using var attempt = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        Assert.Equal(("unavailable", HttpStatusCode.Conflict), (shown.RootElement.GetProperty("state").GetString(), attempt.StatusCode));
        Assert.Empty(shown.RootElement.GetProperty("values").EnumerateArray());
        Assert.DoesNotContain("Nombre posterior", shown.RootElement.GetRawText(), StringComparison.Ordinal);
        await AssertProblemAsync(attempt, HttpStatusCode.Conflict, AssistantErrors.ProposalUnavailableCode);
    }
}
