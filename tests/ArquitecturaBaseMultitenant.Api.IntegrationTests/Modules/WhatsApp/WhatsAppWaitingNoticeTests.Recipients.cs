using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Quién empieza a recibir un aviso que esperaba sin a quién mandárselo, y qué señales deja ese cambio.</summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    /// <summary>
    /// El aviso va al correo principal. Quien entró con el teléfono y verifica un correo todavía no tiene dónde recibirlo: sale cuando ese
    /// correo pasa a ser el principal, porque lo elige o porque quita el teléfono.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_verified_email_wakes_the_notice_once_it_becomes_the_primary_one(bool removesPhone)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var phoneId = await UseOnlyThePhoneAsync(world, desk.Account.UserId);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);

        var email = $"{Guid.NewGuid():N}@example.test";
        var emailId = await VerifyEmailAsync(world, desk.Client, email);
        await world.DeliverAsync(Ct);
        Assert.Empty(await EmailsAsync(world.Host, email));
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        using var changed = removesPhone
            ? await desk.Client.DeleteAsync($"/api/me/login-methods/{phoneId}", Ct)
            : await desk.Client.PutAsJsonAsync($"/api/me/login-methods/{emailId}/primary", new { }, Ct);
        Assert.True(changed.StatusCode == HttpStatusCode.NoContent, await changed.Content.ReadAsStringAsync(Ct));
        await world.DeliverAsync(Ct);
        Assert.Single(await EmailsAsync(world.Host, email));
        Assert.True(await desk.IsMarkedAsync(team, Ct));
    }

    /// <summary>
    /// Lo que todavía no vence ya tiene su señal, y la fecha del Asistente también. Quien verifica un correo solo hace mirar lo vencido: si
    /// cada cuenta volviera a agendar lo demás, se juntarían tantas señales iguales como personas.
    /// </summary>
    [Fact]
    public async Task Accounts_that_verify_their_email_leave_a_single_signal_for_the_date_of_the_assistant()
    {
        await using var world = AssistantWorld(new WhatsAppAssistantTurnTests.FakeAgent());
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await ChangeAssistantAsync(world, desk, enabled: true, DateOnly.FromDateTime(world.Now.UtcDateTime).AddDays(30));
        await world.DeliverAsync(Ct);
        await desk.WaitAsync(await desk.TeamAsync(30, Ct), minutesAgo: 3, Ct);
        var scheduled = Scheduled();
        Assert.Equal(2, scheduled.Length);
        Assert.Single(scheduled, signal => signal.AssistantExpiryUtc is not null);

        for (var person = 0; person < 3; person++)
        {
            using var client = WhatsAppAttentionJourney.Client(world.Host);
            var member = await AccountJourney.RegisterAsync(world.Host, client, Ct);
            await OrganizationJourney.AddActiveMemberAsync(factory, desk.TenantId, member.UserId, Ct);
            await VerifyEmailAsync(world, client, $"{Guid.NewGuid():N}@example.test");
            await world.DeliverAsync(Ct);
        }

        Assert.Equal(scheduled, Scheduled());

        CheckWhatsAppWaitingNotices[] Scheduled() => [.. world.Pending.Select(signal => signal.Message)
            .OfType<CheckWhatsAppWaitingNotices>().Where(signal => signal.TenantId == desk.TenantId)];
    }

    /// <summary>
    /// A la organización que vuelve no le alcanza con mirar lo vencido. Mientras está suspendida las señales llegan sin efecto, y el chat que
    /// atendía el Asistente cuando lo apagan no deja otra: sin agendarlo al volver, nadie se enteraría a su hora.
    /// </summary>
    [Fact]
    public async Task A_returning_organization_schedules_again_what_is_not_due_yet()
    {
        await using var world = AssistantWorld(new WhatsAppAssistantTurnTests.FakeAgent());
        var desk = await world.OrganizationAsync(Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(world.Host.Services, desk.TenantId);
        await SetCustomersAttentionAsync(world, desk, WhatsAppAttentionMode.Assistant);
        await desk.RouteToTeamAsync(await desk.TeamAsync(10, Ct), minutesAgo: 3, Ct);
        world.FreezeClock();
        await ChangeOrganizationAsync(world.Host, desk.TenantId, organization => organization.Suspend());
        await ChangeAssistantAsync(world, desk, enabled: false);
        await world.DeliverAsync(Ct);
        Assert.DoesNotContain(world.Pending, signal => signal.Message.TenantId == desk.TenantId);

        await ChangeOrganizationAsync(world.Host, desk.TenantId, organization => organization.Activate());
        await world.DeliverAsync(Ct);
        Assert.Empty(await desk.EmailsAsync(Ct));
        await world.AdvanceAsync(TimeSpan.FromMinutes(8), Ct);
        Assert.Single(await desk.EmailsAsync(Ct));
    }

    [Fact]
    public async Task The_only_person_of_a_platform_team_gets_the_notice_when_the_account_returns()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        var desk = await world.PlatformAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);
        using var op = await OperatorAsync(world);

        await ChangeAccountAsync("suspend");
        await world.DeliverAsync(Ct);
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        await ChangeAccountAsync("reactivate");
        await world.DeliverAsync(Ct);
        Assert.True(await desk.IsMarkedAsync(team, Ct));
        Assert.Single(await desk.EmailsAsync(Ct));

        async Task ChangeAccountAsync(string action)
        {
            using var changed = await PlatformJourney.PostAsync(op, $"/api/platform/accounts/{desk.Account.UserId}/{action}",
                new { reason = "Prueba del aviso de espera" }, Ct);
            Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
        }
    }

    /// <summary>La señal de la segunda página sigue desde la última organización de la primera: a cada una le llega la suya, una sola vez.</summary>
    [Fact]
    public async Task A_change_in_an_account_reaches_all_its_organizations_from_page_to_page()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        using var client = WhatsAppAttentionJourney.Client(world.Host);
        var account = await AccountJourney.RegisterAsync(world.Host, client, Ct);
        var organizations = await StageOrganizationsAsync(world, WhatsAppWaitingNoticeTriggerService.PageSize + 1);
        await using (var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString))
        await using (var join = admin.CreateCommand("""
            INSERT INTO identity."UserTenantAccesses" ("UserId", "TenantId", "Status", "JoinedAtUtc") SELECT $1, id, 'Active', now() FROM unnest($2) AS id
            """))
        {
            join.Parameters.AddWithValue(account.UserId);
            join.Parameters.AddWithValue(organizations.ToArray());
            Assert.Equal(organizations.Count, await join.ExecuteNonQueryAsync(Ct));
        }

        await WaitingNoticeWorld.ConsumeAsync(world.Host, new RecheckWhatsAppWaitingNotices(AccountId: account.UserId), Ct);
        var next = Assert.Single(world.Pending.Select(signal => signal.Message).OfType<RecheckWhatsAppWaitingNotices>());
        Assert.Equal(organizations.Order().Take(WhatsAppWaitingNoticeTriggerService.PageSize), CheckedOrganizations(world).Order());

        await WaitingNoticeWorld.ConsumeAsync(world.Host, next, Ct);
        Assert.Equal(organizations.Order(), CheckedOrganizations(world).Order());
        Assert.Single(world.Pending, signal => signal.Message is RecheckWhatsAppWaitingNotices);
    }

    /// <summary>La cuenta queda como la de quien se registró con el teléfono: verificado, principal y sin ningún correo.</summary>
    private static async Task<Guid> UseOnlyThePhoneAsync(WaitingNoticeWorld world, Guid userId)
    {
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var method = LoginMethod.CreatePhone(userId, phone);
        Assert.True(method.Verify(world.Now.UtcDateTime).IsSuccess);
        Assert.True(method.MakePrimary().IsSuccess);
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var methods = services.GetRequiredService<ILoginMethodRepository>();
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await methods.ClearPrimaryAsync(userId, ct);
            foreach (var email in await methods.ListByUserIdAsync(userId, ct)) methods.Remove(email);
            methods.Add(method);
            await services.GetRequiredService<IUserRepository>().SetPrimaryContactAsync(userId, null, phone, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return method.Id;
    }

    /// <summary>Suma un correo en «Mi cuenta» y lo verifica con el código que recibe.</summary>
    private static async Task<Guid> VerifyEmailAsync(WaitingNoticeWorld world, HttpClient client, string email)
    {
        using var added = await AccountJourney.PostAsync(client, "/api/me/login-methods", new { email }, Ct);
        Assert.True(added.StatusCode == HttpStatusCode.Accepted, await added.Content.ReadAsStringAsync(Ct));
        var methodId = (await added.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("methodId").GetGuid();
        var code = await PickupCodeReader.ReadAsync(world.Host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(client, $"/api/me/login-methods/{methodId}/verify", new { code }, Ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(Ct));
        return methodId;
    }
}
