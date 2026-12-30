using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// ADR 0068 §8 al atar los sujetos del turno: una propuesta por mensaje, con el código de esa regla; y la nueva anterior se
/// reemplaza tomándola con lock (guardado.md), así un intento de guardarla que la tiene termina antes, conserva su clave y
/// el turno no pierde su propuesta con un conflicto de concurrencia.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantProposalWriterTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_second_proposal_for_the_message_of_the_turn_breaks_the_one_per_turn_rule()
    {
        var (owner, tenantId, actor) = await SessionAsync("Una propuesta por turno");
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, owner, Access.Business);
        var first = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, Action.Id, Action.Version, Values());

        var saved = await SaveAsTurnAsync(actor, conversation.Id, first.MessageId);

        Assert.True(saved.IsFailure);
        Assert.Equal(AssistantErrors.ActionOnePerTurnCode, saved.Error.Code);
    }

    [Fact]
    public async Task Replacing_the_previous_proposal_waits_for_an_attempt_that_holds_it_and_keeps_its_key()
    {
        var (owner, tenantId, actor) = await SessionAsync("Reemplazo con un intento");
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, owner, Access.Business);
        var previous = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, Action.Id, Action.Version, Values());
        var nextMessage = await MessageAsync(tenantId, conversation.Id);
        var attemptKey = Guid.NewGuid();
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // POST attempts: toma la anterior FOR UPDATE, suma su clave y confirma recién cuando se lo sueltan.
        var attempt = Task.Run(async () =>
        {
            using var scope = factory.Services.CreateScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var held = await services.GetRequiredService<IAssistantProposalRepository>().LockAsync(owner, Access.Business, previous.Id, ct);
                Assert.NotNull(held);
                held.AddAttemptKey(attemptKey, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                locked.SetResult();
                await release.Task.WaitAsync(ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }, Ct);
        await locked.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        var turn = SaveAsTurnAsync(actor, conversation.Id, nextMessage);
        await WaitForProposalLockAsync(turn);
        release.SetResult();

        Assert.True((await attempt).IsSuccess);
        var saved = await turn;
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        var stored = await StoredAsync(tenantId, previous.Id);
        Assert.Equal(AssistantProposalStatus.Replaced, stored.State);
        Assert.Equal(attemptKey, Assert.Single(stored.ReadAttemptKeys()).Key);
    }

    [Fact]
    public async Task Invitations_only_replace_an_invitation_to_the_same_address_and_keep_other_actions()
    {
        var (owner, tenantId, actor) = await SessionAsync("Invitaciones independientes");
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, owner, Access.Business);
        var invitation = OrganizationUserActionSource.Actions.Single(item => item.Id == "users.invite");
        static AssistantProposalValues Invite(string email) => new(null, [AssistantTestData.Written("email", email, email)]);
        var ana = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, invitation.Id, invitation.Version, Invite("ana@example.com"));
        var pedro = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, invitation.Id, invitation.Version, Invite("pedro@example.com"));
        var role = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, Action.Id, Action.Version, Values());

        var correction = new AssistantActionResolution(invitation, null, null, Invite("ana@example.com").Values);
        var saved = await SaveAsTurnAsync(actor, conversation.Id, await MessageAsync(tenantId, conversation.Id), correction);

        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        Assert.Equal(AssistantProposalStatus.Replaced, (await StoredAsync(tenantId, ana.Id)).State);
        Assert.Equal(AssistantProposalStatus.New, (await StoredAsync(tenantId, pedro.Id)).State);
        Assert.Equal(AssistantProposalStatus.New, (await StoredAsync(tenantId, role.Id)).State);
    }

    [Fact]
    public void A_correction_needs_the_same_resolved_target_and_action_version()
    {
        var edit = RoleActionSource.Actions.Single(item => item.Id == "roles.edit");
        var target = Guid.NewGuid();
        var row = AssistantProposal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), edit.Id, edit.Version,
            AssistantTurnJson.Serialize(Values()), target, 7, DateTime.UnixEpoch);
        var correction = new AssistantActionResolution(edit, target, 7, [AssistantTestData.Written("name", "Ventas del sur")]);

        Assert.True(AssistantProposalCorrectionPolicy.Corrects(row, correction));
        Assert.False(AssistantProposalCorrectionPolicy.Corrects(row, correction with { Action = edit with { Version = edit.Version + 1 } }));
        Assert.False(AssistantProposalCorrectionPolicy.Corrects(row, correction with { TargetId = null }));
        Assert.False(AssistantProposalCorrectionPolicy.Corrects(row, correction with
        {
            TargetId = Guid.NewGuid(),
            Values = [AssistantTestData.Written("name", $"Reemplazá {row.Id}")],
        }));
    }

    [Fact]
    public async Task History_returns_the_state_but_no_values_for_a_target_that_cannot_be_revalidated()
    {
        var (owner, tenantId, actor) = await SessionAsync("Historia de propuestas");
        var conversation = await AssistantTestData.ConversationAsync(factory, tenantId, owner, Access.Business);
        var missing = await AssistantTestData.ProposalAsync(factory, tenantId, conversation.Id, owner, "roles.edit", 1,
            new AssistantProposalValues("Confidencial", [AssistantTestData.Written("name", "Nombre privado")]), Guid.NewGuid(), 7);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var current = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        using var active = services.GetRequiredService<IExecutionActorScope>().Enter(current.Value);
        var history = await services.GetRequiredService<AssistantProposalHistoryBuilder>()
            .HistoryAsync(owner, Access.Business, conversation.Id, [missing.MessageId], Ct);
        using var entry = JsonDocument.Parse(history[missing.MessageId]);
        Assert.Equal("unavailable", entry.RootElement.GetProperty("state").GetString());
        Assert.False(entry.RootElement.TryGetProperty("propose_action", out _));
        Assert.DoesNotContain("Confidencial", history[missing.MessageId], StringComparison.Ordinal);
        Assert.DoesNotContain("Nombre privado", history[missing.MessageId], StringComparison.Ordinal);
    }

    [Fact]
    public void History_only_sends_the_scalar_before_while_the_same_version_is_visible()
    {
        var action = RoleActionSource.Actions.Single(item => item.Id == "roles.edit") with
        {
            Fields =
            [
                new() { Name = "limit", Type = AssistantActionFieldType.WholeNumber },
                new() { Name = "name", Type = AssistantActionFieldType.Text },
            ],
        };
        var target = Guid.NewGuid();
        var value = JsonSerializer.SerializeToElement(12);
        var name = AssistantTestData.Written("name", "Ventas");
        var stored = new AssistantProposalValues("Destino", [new("limit", value, value, null), name]);
        var row = AssistantProposal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), action.Id, action.Version,
            AssistantTurnJson.Serialize(stored), target, 7, DateTime.UnixEpoch);
        var response = new AssistantProposalResponse(row.Id, row.ConversationId, AssistantProposalKind.Action, action.Id, action.Version,
            AssistantProposalState.New, null, [new("limit", value, null, null) { Before = "8" },
                new("name", name.Written, null, null) { Before = "Privado" }], new(target, "Privado", 7, null), 7, null);
        var view = new AssistantProposalView(response, action, new(new(target, "Privado", 7), []));

        var rendered = AssistantProposalHistoryBuilder.RenderAction(row, view);
        using var entry = JsonDocument.Parse(rendered);
        var values = entry.RootElement.GetProperty("propose_action").GetProperty("values");
        Assert.Equal("8", values[0].GetProperty("before").GetString());
        Assert.False(values[1].TryGetProperty("before", out _));
        Assert.DoesNotContain("Privado", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(target.ToString(), rendered, StringComparison.Ordinal);

        var changed = response with { Target = response.Target! with { Version = 8 } };
        Assert.Equal("{\"state\":\"unavailable\"}", AssistantProposalHistoryBuilder.RenderAction(row, view with { Response = changed }));
        var upgraded = view with { Action = action with { Version = action.Version + 1 } };
        Assert.Equal("{\"state\":\"unavailable\"}", AssistantProposalHistoryBuilder.RenderAction(row, upgraded));
        Assert.Equal("{\"state\":\"unavailable\"}", AssistantProposalHistoryBuilder.RenderAction(row, view with { Review = null }));
    }

    private static AssistantActionDefinition Action => RoleActionSource.Actions[0];

    private static AssistantProposalValues Values() => new(null, [AssistantTestData.Written("name", "Ventas", "ventas-id")]);

    private async Task<(Guid Owner, Guid TenantId, ExecutionActor Actor)> SessionAsync(string organization)
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, organization, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return (account.UserId, tenantId, await AssistantExecutionActorTests.CaptureAsync(client));
    }

    // Como el turno: con el actor revalidado del worker, ata la propuesta aceptada al mensaje en su transacción.
    private async Task<Result> SaveAsTurnAsync(ExecutionActor actor, Guid conversationId, Guid messageId,
        AssistantActionResolution? resolution = null)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
        using (services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value))
        {
            var turn = AssistantTurn.Create(conversationId, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            turn.Bind(Guid.NewGuid(), messageId, Guid.NewGuid());
            var accepted = new AssistantActionToolData
            {
                Outcome = AssistantActionToolData.Accepted,
                ProposalId = Guid.CreateVersion7(),
                Resolution = resolution ?? new AssistantActionResolution(Action, null, null, Values().Values),
            };
            return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct => services.GetRequiredService<AssistantProposalWriter>().SaveAsync(turn, accepted, ct), CommitPolicy.OnSuccess, Ct);
        }
    }

    private async Task<Guid> MessageAsync(Guid tenantId, Guid conversationId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var message = AssistantMessage.Create(conversationId, "Assistant", "Complete", "Te preparé otra propuesta.",
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(message);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return message.Id;
    }

    private async Task<AssistantProposal> StoredAsync(Guid tenantId, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await services.GetRequiredService<ApplicationDbContext>().Set<AssistantProposal>().AsNoTracking().SingleAsync(row => row.Id == id, Ct);
    }

    // El turno espera la fila que tiene el intento: con el lock, al leerla; sin él, recién al escribirla.
    private async Task WaitForProposalLockAsync(Task turn)
    {
        // PostgreSQL oculta la consulta de mt_app a mt_owner; el bootstrap permite observar sus locks.
        await using var connection = new NpgsqlConnection(factory.BootstrapConnectionString);
        await connection.OpenAsync(Ct);
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (turn.IsCompleted) return;
            await using var command = connection.CreateCommand();
            // El servidor es compartido: solo cuenta la espera en la base de esta fábrica.
            command.CommandText = "SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock' AND query LIKE '%AssistantProposals%')";
            command.Parameters.AddWithValue("database", factory.DatabaseName);
            if ((bool)(await command.ExecuteScalarAsync(Ct))!) return;
            await Task.Delay(10, Ct);
        }
        Assert.Fail("The turn did not wait for the proposal held by the attempt.");
    }
}
