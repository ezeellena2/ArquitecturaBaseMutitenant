using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Una propuesta deja de servir si cambia el dato nombrado aunque siga en la misma carpeta o conserve sus valores.</summary>
public sealed partial class AssistantActionContractTests
{
    private const string PersonalValues = "formpersondata.values.edit@1";

    [Theory]
    [InlineData(PersonalValues, false)]
    [InlineData(PersonalValues, true)]
    [InlineData("roles.remove@1", false)]
    [InlineData("formdocuments.discard@1", false)]
    [InlineData("formpersondata.create@1", false)]
    public async Task A_different_post_using_the_attempt_key_cannot_apply_a_proposal(string action, bool revoke)
    {
        var scenario = await Scenarios.Single(source => source.Actions.Contains(action)).PrepareAsync(factory, action, Ct);
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: false);
        var path = Root + proposal.Id.ToString("D");
        var key = Guid.Parse(await AttemptAsync(client, path));
        using var created = await AssistantActionRequests.PostAsync(client, "/api/roles", new
        {
            name = "Consulta de avisos",
            scope = "Organization",
            permissions = new[] { Permissions.Assistant.Use },
        }, key, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        Assert.NotNull(created.Headers.Location);
        if (revoke) await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, scenario.TenantId, false);

        using var shown = await ReadAsync(client, path);
        var history = await HistoryStateAsync(actor, proposal);
        using var attempt = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        var stored = await FormFolderTestData.InTenantAsync(factory, scenario.TenantId, db => db.Set<AssistantProposal>()
            .AsNoTracking().SingleAsync(row => row.Id == proposal.Id, Ct));
        var expected = revoke ? "unavailable" : "new";
        Assert.Equal((expected, expected, revoke ? HttpStatusCode.Conflict : HttpStatusCode.OK, AssistantProposalStatus.New),
            (shown.RootElement.GetProperty("state").GetString(), history, attempt.StatusCode, stored.State));
        Assert.Null(stored.AppliedLocation);
        Assert.DoesNotContain(created.Headers.Location.OriginalString, shown.RootElement.GetRawText(), StringComparison.Ordinal);
        if (revoke)
        {
            await AssertProblemAsync(attempt, HttpStatusCode.Conflict, AssistantErrors.ProposalUnavailableCode);
            Assert.Single(stored.ReadAttemptKeys());
            return;
        }
        using var next = JsonDocument.Parse(await attempt.Content.ReadAsStringAsync(Ct));
        var nextKey = next.RootElement.GetProperty("idempotencyKey").GetString();
        Assert.NotEqual(key.ToString("D"), nextKey);
        Assert.Equal(nextKey, await AttemptAsync(client, path));
        await AssertStateAsync(client, path, "new", null);
    }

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

    [Theory]
    [InlineData(false, "owner")]
    [InlineData(false, "other")]
    [InlineData(true, "owner")]
    [InlineData(true, "other")]
    [InlineData(false, "noSave")]
    [InlineData(false, "renamed")]
    [InlineData(false, "corrected")]
    [InlineData(true, "corrected")]
    [InlineData(false, "later")]
    [InlineData(false, "empty")]
    [InlineData(true, "unchanged")]
    [InlineData(false, "during")]
    public async Task Only_the_proposers_save_can_mark_person_values_as_applied(bool existing, string change)
    {
        var scenario = await Scenarios.Single(source => source.Actions.Contains(PersonalValues)).PrepareAsync(factory, PersonalValues, Ct);
        using var client = scenario.Client;
        var seed = scenario with
        {
            SaveAsync = (sender, review, key, ct) => scenario.SaveAsync(sender, WithFileNumber(review, "Inicial"), key, ct),
        };
        var (actor, proposal) = await SealedProposalAsync(seed, existing);
        var path = Root + proposal.Id.ToString("D");
        if (change == "noSave")
        {
            Assert.Null(proposal.BaseVersion);
            using var premature = await client.PostAsJsonAsync(path + "/applied", new { version = 0 }, Ct);
            using var persisted = await ReadAsync(client, path);
            Assert.Equal((HttpStatusCode.Conflict, "new"), (premature.StatusCode, persisted.RootElement.GetProperty("state").GetString()));
            Assert.Equal("new", await HistoryStateAsync(actor, proposal));
            Assert.True(Guid.TryParse(await AttemptAsync(client, path), out _));
            return;
        }
        var accepted = await ProposeAsync(actor, Arguments(PersonalValues, scenario.Valid));
        var current = await ReviewAsync(actor, accepted.Resolution!);
        Assert.Equal(proposal.BaseVersion ?? 0, current.Target!.Version);
        using var other = change == "other" ? await FormsTestData.MemberAsync(factory, scenario.TenantId, Permissions.Users.Manage) : null;
        var submitted = change switch
        {
            "corrected" => WithFileNumber(current, "Corregido"),
            "empty" => current with { Values = [] },
            "unchanged" => WithFileNumber(current, "Inicial"),
            _ => current,
        };
        using var saved = await scenario.SaveAsync(other ?? client, submitted, null, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        using var result = JsonDocument.Parse(await saved.Content.ReadAsStringAsync(Ct));
        var version = result.RootElement.GetProperty("version").GetUInt32();
        if (change is "empty" or "unchanged")
        {
            Assert.Equal(current.Target.Version, version);
            using var unchanged = await client.PostAsJsonAsync(path + "/applied", new { version }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, unchanged.StatusCode);
            await AssertStateAsync(client, path, "new", null);
            return;
        }
        Assert.NotEqual(current.Target.Version, version);
        if (change == "during")
        {
            await AssertConcurrentRenameAsync(scenario, current, path, version);
            return;
        }
        if (change == "owner" && !existing)
        {
            using var switched = await FormsTestData.MemberAsync(factory, scenario.TenantId, Permissions.Users.Manage, Permissions.Assistant.Use);
            await AssistantExecutionActorTests.AcceptNoticeAsync(switched, "/api/organization/assistant/notice");
            using var foreign = await switched.PostAsJsonAsync(path + "/applied", new { version }, Ct);
            await AssertProblemAsync(foreign, HttpStatusCode.NotFound, AssistantErrors.ProposalNotFoundCode);
            await AssertStateAsync(client, path, "unavailable", "version");
        }

        // El aviso de la pantalla lleva la versión que acaba de devolver el PUT. Otra cuenta puede guardar incluso los mismos valores.
        if (change == "renamed")
        {
            var affected = await FormFolderTestData.InTenantAsync(factory, scenario.TenantId, db => db.Set<FormPersonDataDefinition>()
                .Where(row => row.Key == "legajo").ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, "Nombre posterior"), Ct));
            Assert.Equal(1, affected);
        }
        if (change == "later")
        {
            var next = WithFileNumber(current, "Posterior") with { Target = current.Target with { Version = version } };
            using var later = await scenario.SaveAsync(client, next, null, Ct);
            Assert.True(later.IsSuccessStatusCode, await later.Content.ReadAsStringAsync(Ct));
            using var old = await client.PostAsJsonAsync(path + "/applied", new { version }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, old.StatusCode);
            using var updated = JsonDocument.Parse(await later.Content.ReadAsStringAsync(Ct));
            version = updated.RootElement.GetProperty("version").GetUInt32();
        }
        var permitted = change is "owner" or "corrected";
        if (permitted)
        {
            using var unrelated = await client.PostAsJsonAsync(path + "/applied", new { version = version + 1 }, Ct);
            Assert.Equal(HttpStatusCode.Conflict, unrelated.StatusCode);
        }
        using var applied = await client.PostAsJsonAsync(path + "/applied", new { version }, Ct);
        using var retry = await client.PostAsJsonAsync(path + "/applied", new { version }, Ct);
        using var shown = await ReadAsync(client, path);
        var state = shown.RootElement.GetProperty("state").GetString();
        Assert.Equal(permitted ? (HttpStatusCode.OK, "applied") : (HttpStatusCode.Conflict, "unavailable"), (applied.StatusCode, state));
        Assert.Equal(applied.StatusCode, retry.StatusCode);
        if (!permitted) await AssertObsoleteAsync(client, path);
        Assert.Equal(state, await HistoryStateAsync(actor, proposal));
    }

    private async Task AssertConcurrentRenameAsync(AssistantActionScenario scenario, AssistantActionReview current, string path, uint version)
    {
        var definition = Guid.Parse(current.Values.Single(value => value.FieldName == "Legajo").Field);
        var key = AdvisoryLockKeys.For(scenario.TenantId, "forms-person-data", definition);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> marking;
        await using (connection)
        await using (transaction)
        {
            marking = scenario.Client.PostAsJsonAsync(path + "/applied", new { version }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(marking.IsCompleted);
            var changed = await FormFolderTestData.InTenantAsync(factory, scenario.TenantId, db => db.Set<FormPersonDataDefinition>()
                .Where(row => row.Id == definition).ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, "Nombre posterior"), Ct));
            Assert.Equal(1, changed);
            await transaction.CommitAsync(Ct);
        }
        using var response = await marking;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertObsoleteAsync(scenario.Client, path);
    }

    private static AssistantActionReview WithFileNumber(AssistantActionReview review, string number) =>
        review with
        {
            Values = review.Values.Select(value => value.FieldName == "Legajo"
                ? value with { Value = JsonSerializer.SerializeToElement(number) } : value).ToArray(),
        };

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
