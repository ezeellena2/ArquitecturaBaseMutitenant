using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// El canal vinculado confirma por su puerto lo que se guarda con un botón: dos copias, la aplicación a la vez, el permiso perdido y lo
/// que exige pantalla. No activa WhatsApp: entra como lo va a hacer su consumidor.
/// </summary>
public sealed partial class AssistantActionContractTests
{
    public static TheoryData<string> ButtonActions() =>
    [
        "users.invite@1", "users.invitation.resend@1", "modules.request@1", "formpersondata.create@1", "formpersondata.edit@1",
        "formpersondata.values.edit@1", "formdocuments.reopen@1", "catalogoptions.edit@1", "forms.settings.edit@2", "formfolders.create@1",
        "formfolders.edit@1", "formfolders.move@1", "formfolders.forms.assign@1", "forms.folders.assign@1", "formcatalogs.folders.assign@1",
    ];

    [Theory]
    [MemberData(nameof(ButtonActions))]
    public async Task A_linked_person_confirms_once_across_two_copies_and_the_application_sees_it(string action)
    {
        var scenario = await ButtonScenarioAsync(action);
        using var client = scenario.Client;
        var (_, proposal) = await SealedProposalAsync(scenario, existing: false);
        await using var second = factory.WithWebHostBuilder(_ => { });
        var audits = await AuditsAsync(scenario.TenantId);

        var first = await ConfirmAsync(factory.Services, scenario, proposal);
        Assert.True(first.IsSuccess, first.Error.Code);
        Assert.Equal((proposal.Id, action, LinkedPersonActionOutcome.Saved), (first.Value.ProposalId, first.Value.Action, first.Value.Outcome));
        Assert.NotEmpty(first.Value.Title);
        var written = await AuditsAsync(scenario.TenantId);
        Assert.NotEqual(audits.Count, written.Count);
        Assert.All(await ChannelsAsync(scenario, written.Except(audits)), channel => Assert.Equal(AuditChannel.WhatsApp, channel));

        var repeated = await ConfirmAsync(second.Services, scenario, proposal);
        Assert.Equal(LinkedPersonActionOutcome.AlreadyDone, repeated.Value.Outcome);
        Assert.Equal(written, await AuditsAsync(scenario.TenantId));
        var path = Root + proposal.Id.ToString("D");
        await AssertStateAsync(client, path, "applied", null);
        using var attempt = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        await AssertProblemAsync(attempt, HttpStatusCode.Conflict, AssistantErrors.ProposalAlreadyAppliedCode);
    }

    [Fact]
    public async Task Every_button_action_open_to_the_channel_is_in_the_battery()
    {
        using var scope = factory.Services.CreateScope();
        var open = scope.ServiceProvider.GetServices<Application.Interfaces.Services.IAssistantActionSource>().SelectMany(source => source.Definitions)
            .Where(item => item.ConfirmIn == Application.Models.AssistantActions.AssistantActionConfirmIn.Chat
                && item.Exposure.Allows(Application.Models.Capabilities.CapabilityChannel.WhatsApp, Domain.Users.Access.Business))
            // La de Soporte se prueba con su módulo instalado, en WhatsAppActionButtonTests.
            .Select(item => item.Key).Except(["forms.settings.edit@1", HelpdeskCreate]).Order(StringComparer.Ordinal);
        Assert.Equal(open, ButtonActions().Select(row => row.Data).Order(StringComparer.Ordinal));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Two_taps_and_the_application_at_once_send_a_single_invitation_and_nobody_sees_a_key_error()
    {
        var scenario = await ButtonScenarioAsync("users.invite@1");
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: false);
        var path = Root + proposal.Id.ToString("D");
        var key = Guid.Parse(await AttemptAsync(client, path));
        var review = await ReviewAsync(actor, (await ProposeAsync(actor, Arguments(scenario.Action, scenario.Valid))).Resolution!);
        using var held = new HeldActionWriters(factory);

        // El primer toque queda con la clave tomada y sin guardar: el segundo y la aplicación se cruzan con él de verdad.
        var tap = ConfirmAsync(held.Host.Services, scenario, proposal);
        await held.ReachedAsync();
        Assert.Equal(RequestErrors.InProgress, (await ConfirmAsync(factory.Services, scenario, proposal)).Error);
        using (var application = await scenario.SaveAsync(client, review, key, Ct))
            Assert.False(application.IsSuccessStatusCode);
        Assert.Equal(0, await InvitationsAsync(scenario));
        held.Resume();

        Assert.Equal(LinkedPersonActionOutcome.Saved, (await tap).Value.Outcome);
        Assert.Equal(1, await InvitationsAsync(scenario));
        // La cola repite el mensaje que llegó durante el otro guardado: ya está hecho.
        var later = await ConfirmAsync(factory.Services, scenario, proposal);
        Assert.Equal(LinkedPersonActionOutcome.AlreadyDone, later.Value.Outcome);
        Assert.Equal(1, await InvitationsAsync(scenario));
        await AssertStateAsync(client, path, "applied", null);
        // La pantalla vuelve a pedir la clave y se entera de que ya se guardó.
        using var attempt = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        await AssertProblemAsync(attempt, HttpStatusCode.Conflict, AssistantErrors.ProposalAlreadyAppliedCode);
    }

    [Theory]
    [InlineData("users.invite@1", true)]
    [InlineData("users.invite@1", false)]
    [InlineData("formfolders.edit@1", true)]
    [InlineData("formfolders.edit@1", false)]
    public async Task A_reservation_taken_over_while_its_copy_was_slow_saves_once_and_nobody_sees_a_failure(string action, bool slowSavesFirst)
    {
        var scenario = await ButtonScenarioAsync(action);
        using var client = scenario.Client;
        var (_, proposal) = await SealedProposalAsync(scenario, existing: false);
        var path = Root + proposal.Id.ToString("D");
        var key = Guid.Parse(await AttemptAsync(client, path));
        var before = await AuditsAsync(scenario.TenantId);
        using var slow = new HeldActionWriters(factory);
        using var taker = new HeldActionWriters(factory);

        // Una prepara y se demora más que el tope; la otra retoma la clave y también queda por guardar.
        var first = ConfirmAsync(slow.Host.Services, scenario, proposal);
        await slow.ReachedAsync();
        await HeldActionWriters.AgeReservationAsync(factory, key);
        var second = ConfirmAsync(taker.Host.Services, scenario, proposal);
        await taker.ReachedAsync();
        var (winner, winnerTask, loser, loserTask) = slowSavesFirst ? (slow, first, taker, second) : (taker, second, slow, first);
        winner.Resume();
        var saved = await winnerTask;
        Assert.True(saved.IsSuccess, saved.Error.Code);
        Assert.Equal(LinkedPersonActionOutcome.Saved, saved.Value.Outcome);
        var written = await AuditsAsync(scenario.TenantId);
        Assert.NotEqual(before.Count, written.Count);
        loser.Resume();
        var late = await loserTask;

        Assert.True(late.IsSuccess, late.Error.Code);
        Assert.Equal(LinkedPersonActionOutcome.AlreadyDone, late.Value.Outcome);
        Assert.Equal(written, await AuditsAsync(scenario.TenantId));
        await AssertStateAsync(client, path, "applied", null);
        using var attempt = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        await AssertProblemAsync(attempt, HttpStatusCode.Conflict, AssistantErrors.ProposalAlreadyAppliedCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_the_database_undid_leaves_the_same_key_to_the_channel_and_to_the_application(bool fromApplication)
    {
        var scenario = await ButtonScenarioAsync("users.invite@1");
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: false);
        var path = Root + proposal.Id.ToString("D");
        var key = Guid.Parse(await AttemptAsync(client, path));
        var review = await ReviewAsync(actor, (await ProposeAsync(actor, Arguments(scenario.Action, scenario.Valid))).Resolution!);
        var failures = 0;
        await using var failing = HeldActionWriters.With(factory, () => ++failures == 1
            ? throw new UniqueConstraintViolationException("Another request saved the same unique key first.") : Task.CompletedTask);

        await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => ConfirmAsync(failing.Services, scenario, proposal));
        Assert.Equal(0, await InvitationsAsync(scenario));
        if (fromApplication)
        {
            using var saved = await scenario.SaveAsync(client, review, key, Ct);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        }
        else
        {
            var retry = await ConfirmAsync(failing.Services, scenario, proposal);
            Assert.True(retry.IsSuccess, retry.Error.Code);
            Assert.Equal(LinkedPersonActionOutcome.Saved, retry.Value.Outcome);
        }

        Assert.Equal(1, await InvitationsAsync(scenario));
        await AssertStateAsync(client, path, "applied", null);
    }

    [Fact]
    public async Task What_the_application_already_saved_is_already_done_in_the_channel()
    {
        var scenario = await ButtonScenarioAsync("users.invite@1");
        using var client = scenario.Client;
        var (actor, proposal) = await SealedProposalAsync(scenario, existing: false);
        var review = await ReviewAsync(actor, (await ProposeAsync(actor, Arguments(scenario.Action, scenario.Valid))).Resolution!);
        var key = Guid.Parse(await AttemptAsync(client, Root + proposal.Id.ToString("D")));
        using (var saved = await scenario.SaveAsync(client, review, key, Ct))
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));

        Assert.All(await ChannelsAsync(scenario, await AuditsAsync(scenario.TenantId)), Assert.Null);
        var late = await ConfirmAsync(factory.Services, scenario, proposal);
        Assert.Equal(LinkedPersonActionOutcome.AlreadyDone, late.Value.Outcome);
        Assert.Equal(1, await InvitationsAsync(scenario));
    }

    [Theory]
    [InlineData("users.remove@1")]
    [InlineData("users.status.edit@1")]
    public async Task What_needs_the_screen_is_not_saved_from_the_channel(string action)
    {
        var scenario = await Scenarios.Single(source => source.Actions.Contains(action)).PrepareAsync(factory, action, Ct);
        using var client = scenario.Client;
        var (_, proposal) = await SealedProposalAsync(scenario, existing: false);
        var audits = await AuditsAsync(scenario.TenantId);
        var result = await ConfirmAsync(factory.Services, scenario, proposal);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(LinkedPersonActionOutcome.NeedsScreen, result.Value.Outcome);
        Assert.Equal(audits, await AuditsAsync(scenario.TenantId));
    }

    [Fact]
    public async Task A_lost_permission_another_person_and_another_organization_never_save()
    {
        var scenario = await ButtonScenarioAsync("users.invite@1");
        using var client = scenario.Client;
        var (_, foreign) = await SealedProposalAsync(scenario, existing: false);
        await AssistantTestData.EnableAsync(factory, scenario.OtherTenantId);

        Assert.Equal(AssistantErrors.ProposalNotFoundCode, (await ConfirmAsync(factory.Services, scenario, foreign, scenario.OtherTenantId)).Error.Code);

        var role = await OrganizationUserActionScenarios.CreateRoleAsync(client, "Invita", Permissions.Users.Invite, null, Ct);
        using var delegated = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, delegated, Ct);
        var member = await OrganizationJourney.AddActiveMemberAsync(factory, scenario.TenantId, account.UserId, Ct);
        var assistant = await OrganizationUserActionScenarios.CreateRoleAsync(client, "Pregunta", Permissions.Assistant.Use, null, Ct);
        await OrganizationUserActionScenarios.AssignAsync(client, member, [role, assistant], Ct);
        await AccountJourney.AuthorizeAsync(delegated, "business", Ct, scenario.TenantId);
        var own = scenario with
        {
            Requester = account,
            Client = delegated,
            Valid = RoleActionScenarios.Case(null, ("email", "otra.persona@example.com")),
        };
        var (_, mine) = await SealedProposalAsync(own, existing: false);
        // Con un intento empezado desde la aplicación, el motivo tiene que ser el mismo.
        await AttemptAsync(delegated, Root + mine.Id.ToString("D"));
        Assert.Equal(AssistantErrors.ProposalNotFoundCode, (await ConfirmAsync(factory.Services, own, foreign)).Error.Code);

        await OrganizationUserActionScenarios.AssignAsync(client, member, [assistant], Ct);
        var revoked = await ConfirmAsync(factory.Services, own, mine);
        Assert.Equal(LinkedPersonActionOutcome.Forbidden, revoked.Value.Outcome);
        Assert.Equal(0, await InvitationsAsync(scenario));
    }

    // Algunos casos válidos de la batería dan permisos o tocan demasiado, y suben a la pantalla: acá va uno que queda con botón.
    private async Task<AssistantActionScenario> ButtonScenarioAsync(string action)
    {
        var scenario = await Scenarios.Single(source => source.Actions.Contains(action)).PrepareAsync(factory, action, Ct);
        return action switch
        {
            "users.invite@1" => scenario with { Valid = RoleActionScenarios.Case(null, ("email", OrganizationUserActionScenarios.Email)) },
            "catalogoptions.edit@1" => scenario with
            {
                Valid = RoleActionScenarios.Case(scenario.Valid.Target, ("options", new[] { new { op = "change", key = "ROJ", row = new { text = "Rubí" } } })),
            },
            _ => scenario,
        };
    }

    private static async Task<Result<LinkedPersonActionResult>> ConfirmAsync(IServiceProvider host, AssistantActionScenario scenario,
        AssistantProposal proposal, Guid? tenantId = null)
    {
        await using var consumer = host.CreateAsyncScope();
        var services = consumer.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId ?? scenario.TenantId);
        return await services.GetRequiredService<ILinkedAccountScope>().RunForLinkedAccountAsync<ILinkedPersonActions, LinkedPersonActionResult>(
            scenario.Requester.UserId, (actions, ct) => actions.ConfirmAsync(proposal.Id, _ => Task.FromResult(true), ct), Ct);
    }

    private async Task<AuditChannel?[]> ChannelsAsync(AssistantActionScenario scenario, IEnumerable<Guid> entries)
    {
        using var scope = factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(scenario.TenantId);
        var ids = entries.ToArray();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>().AsNoTracking()
            .Where(row => ids.Contains(row.Id)).Select(row => row.Channel).ToArrayAsync(Ct);
    }

    private async Task<int> InvitationsAsync(AssistantActionScenario scenario)
    {
        using var scope = factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(scenario.TenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>().AsNoTracking()
            .CountAsync(row => row.EntityType == nameof(Invitation) && row.Action == AuditAction.Created, Ct);
    }
}
