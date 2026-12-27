using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>El período sigue a la persona mientras pertenece a la organización. Al salir se comunica una sola vez
/// el que terminó, incluso si al volver se reusa la misma fila de miembro.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class MembershipPeriodTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejoining_with_the_same_role_keeps_the_first_join_date_but_opens_another_period(bool byLogin)
    {
        var ends = new EndRecorder();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IMembershipEndParticipant>(ends)));
        using var owner = Client(host);
        var tenantId = await BusinessAsync(owner);
        using var invited = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, invited, Ct);
        var roles = await owner.GetFromJsonAsync<JsonElement>("/api/roles/paged?scope=Organization&page=1&pageSize=50", Ct);
        var roleId = Assert.Single(roles.GetProperty("items").EnumerateArray(),
            role => role.GetProperty("isSystemRole").GetBoolean()).GetProperty("id").GetGuid();

        var first = await JoinAsync();
        var previous = OpenPeriod(first);
        Assert.NotNull(first.JoinedAtUtc);
        await RemoveAsync(owner, first);
        AssertClosed(await ReadAsync(factory, tenantId, first.Id));
        ends.AssertEnded(first);
        var next = await JoinAsync();
        Assert.Equal(first.Id, next.Id);
        Assert.Equal(first.JoinedAtUtc, next.JoinedAtUtc);
        Assert.NotEqual(previous, OpenPeriod(next));

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var reader = scope.ServiceProvider.GetRequiredService<IMemberReader>();
        Assert.Empty(await reader.ListByPeriodIdsAsync([previous], Ct));
        Assert.Equal(next.PeriodId, (await reader.FindByUserIdAsync(account.UserId, Ct))!.PeriodId);

        async Task<Member> JoinAsync()
        {
            var (invitationId, memberId) = await MembershipInvitation.InviteAsync(factory, owner, tenantId,
                account.Email.Value, [roleId], Ct);
            var pending = await ReadAsync(factory, tenantId, memberId);
            Assert.Equal(MemberStatus.Invited, pending.Status);
            Assert.Null(pending.PeriodId);
            if (byLogin)
            {
                using var login = Client(factory);
                await MembershipInvitation.AcceptByLoginAsync(factory, login, account.Email.Value, Ct);
            }
            else
            {
                await AntiforgeryAsync(invited);
                using var accepted = await AcceptAsync(invited, await TokenAsync(tenantId, invitationId));
                Assert.True(accepted.StatusCode == HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync(Ct));
            }
            var member = await ReadAsync(factory, tenantId, memberId);
            Assert.Equal(account.UserId, member.UserId);
            return member;
        }
    }

    [Fact]
    public async Task Suspensions_of_the_member_and_the_organization_preserve_the_period()
    {
        using var owner = Client(factory);
        var tenantId = await BusinessAsync(owner);
        var memberId = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var member = await ReadAsync(factory, tenantId, memberId);
        var period = OpenPeriod(member);
        var version = member.Version;
        foreach (var active in new[] { false, true, false, true })
        {
            version = await ChangeStatusAsync(owner, memberId, version, active);
            var current = await ReadAsync(factory, tenantId, memberId);
            Assert.Equal(active ? MemberStatus.Active : MemberStatus.Inactive, current.Status);
            Assert.Equal(period, current.PeriodId);
        }

        using var platform = Client(factory);
        await AuthorizePlatformAsync(factory, platform);
        foreach (var action in new[] { "suspend", "reactivate" })
        {
            await ChangeTenantAsync(platform, tenantId, action);
            Assert.Equal(period, (await ReadAsync(factory, tenantId, memberId)).PeriodId);
        }
    }

    [Fact]
    public async Task Only_current_periods_in_this_organization_are_read_together_in_one_query()
    {
        using var owner = Client(factory);
        var tenantId = await BusinessAsync(owner);
        var active = await ReadAsync(factory, tenantId);
        var activePeriod = OpenPeriod(active);
        var inactive = await ReadAsync(factory, tenantId,
            await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct));
        var inactivePeriod = OpenPeriod(inactive);
        await ChangeStatusAsync(owner, inactive.Id, inactive.Version, false);
        var leaving = await ReadAsync(factory, tenantId,
            await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Bruno", Ct));
        var ended = OpenPeriod(leaving);
        await RemoveAsync(owner, leaving);
        using var otherOwner = Client(factory);
        var otherId = await BusinessAsync(otherOwner);
        var foreign = OpenPeriod(await ReadAsync(factory, otherId));

        var counter = new QueryCounter();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(counter))));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var reader = services.GetRequiredService<IMemberReader>();
        counter.Target = services.GetRequiredService<ApplicationDbContext>();
        var rows = await reader.ListByPeriodIdsAsync([activePeriod, inactivePeriod, ended, foreign], Ct);
        Assert.Equal(1, counter.Count);
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, row => row.PeriodId == activePeriod && row.MemberId == active.Id
            && row.UserId == active.UserId && row.Status == MemberStatus.Active);
        Assert.Contains(rows, row => row.PeriodId == inactivePeriod && row.MemberId == inactive.Id
            && row.UserId == inactive.UserId && row.Status == MemberStatus.Inactive);
        Assert.Empty(await reader.ListByPeriodIdsAsync([foreign], Ct));
        Guid[] full = [.. Enumerable.Range(1, 499).Select(_ => Guid.NewGuid()), activePeriod];
        Assert.Equal(active.Id, Assert.Single(await reader.ListByPeriodIdsAsync(full, Ct)).MemberId);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ListByPeriodIdsAsync([.. full, inactivePeriod], Ct));
    }

    [Fact]
    public async Task Two_copies_accepting_together_open_only_the_winners_period()
    {
        using var owner = Client(factory);
        var tenantId = await BusinessAsync(owner);
        var (invitationId, memberId) = await MembershipInvitation.InviteAsync(factory, owner, tenantId,
            $"simultanea-{Guid.NewGuid():N}@example.test", [], Ct);
        var token = await TokenAsync(tenantId, invitationId);
        Guid? winningPeriod = null;
        var hold = new CommitHold(context =>
        {
            var member = context.ChangeTracker.Entries<Member>().SingleOrDefault(entry => entry.Entity.Id == memberId);
            if (member?.Entity.Status != MemberStatus.Active) return false;
            winningPeriod = member.Entity.PeriodId;
            return true;
        });
        await using var copy = factory.WithWebHostBuilder(hold.Install);
        using var first = Client(copy);
        using var second = Client(factory);
        await AntiforgeryAsync(first);
        await AntiforgeryAsync(second);

        var (accepted, refused) = await hold.RaceAsync(copy.Services,
            () => AcceptAsync(first, token), () => AcceptAsync(second, token), Ct);
        using var winner = await accepted;
        using var loser = await refused;
        Assert.True(hold.SecondWaited);
        Assert.Equal(HttpStatusCode.OK, winner.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        Assert.Equal(InvitationErrors.AlreadyUsedCode,
            (await loser.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var saved = await ReadAsync(factory, tenantId, memberId);
        Assert.Equal(winningPeriod, OpenPeriod(saved));
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members
            .CountAsync(row => row.UserId == saved.UserId, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revocation_before_acceptance_notifies_without_a_period(bool hasAccount)
    {
        var ends = new EndRecorder();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IMembershipEndParticipant>(ends)));
        using var owner = Client(host);
        var tenantId = await BusinessAsync(owner);
        using var client = Client(factory);
        var email = hasAccount ? (await AccountJourney.RegisterAsync(factory, client, Ct)).Email.Value
            : $"revocada-{Guid.NewGuid():N}@example.test";
        var (invitationId, memberId) = await MembershipInvitation.InviteAsync(factory, owner, tenantId, email, [], Ct);
        var pending = await ReadAsync(factory, tenantId, memberId);
        Assert.Null(pending.PeriodId);

        using var response = await owner.DeleteAsync($"/api/users/invitations/{invitationId}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        ends.AssertEnded(pending);
        var after = await ReadAsync(factory, tenantId, memberId);
        Assert.Equal(hasAccount ? MemberStatus.Invited : MemberStatus.Removed, after.Status);
        Assert.Null(after.PeriodId);
    }

    [Fact]
    public async Task Deleting_an_account_ends_the_two_business_periods_and_the_personal_one()
    {
        using var person = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        var personalId = (await person.GetFromJsonAsync<JsonElement>("/api/me", Ct)).GetProperty("activeTenantId").GetGuid();
        var memberships = new List<Member> { await ReadAsync(factory, personalId) };
        for (var index = 0; index < 2; index++)
        {
            using var owner = Client(factory);
            var tenantId = await BusinessAsync(owner);
            var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
            memberships.Add(await ReadAsync(factory, tenantId, memberId));
        }
        Assert.Equal(3, memberships.Select(OpenPeriod).Distinct().Count());
        using var response = await AccountJourney.PostAsync(person, "/api/me/deletion", new { reason = "Cierro mi cuenta" }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var due = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("scheduledForUtc").GetDateTimeOffset();
        var ends = new EndRecorder();
        await using var worker = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            DueDeletions.UseClock(services, new FakeTimeProvider(due.AddSeconds(1)));
            services.AddSingleton<IMembershipEndParticipant>(ends);
        }));

        await DueDeletions.RunAsync(worker.Services, Ct);

        foreach (var before in memberships)
        {
            ends.AssertEnded(before, MemberRemovalReason.AccountDeleted);
            if (before.TenantId != personalId)
            {
                AssertClosed(await ReadAsync(factory, before.TenantId, before.Id));
                continue;
            }

            // Al cerrar el espacio personal se borra la membresía completa, después de avisar a los módulos.
            await using var scope = factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(personalId);
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.AnyAsync(Ct));
        }
    }

    [Fact]
    public async Task Business_signup_opens_a_private_period_and_approval_does_not_replace_it()
    {
        // La configuración del alta se cambia únicamente en esta base.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var platform = Client(isolated);
        await AuthorizePlatformAsync(isolated, platform);
        foreach (var requiresApproval in new[] { false, true })
        {
            if (requiresApproval)
            {
                var settings = await platform.GetFromJsonAsync<JsonElement>("/api/platform/settings", Ct);
                using var updated = await platform.PutAsJsonAsync("/api/platform/settings", new
                {
                    consumerSignup = "Open",
                    businessSignup = "RequiresApproval",
                    maxOwnedOrganizations = 1,
                    salesEmail = "ventas@example.test",
                    supportEmail = "soporte@example.test",
                    version = settings.GetProperty("version").GetUInt32(),
                    reason = "Alta con aprobación",
                }, Ct);
                await SavedVersion.ReadAsync(updated, Ct);
            }

            using var owner = Client(isolated);
            var tenantId = await SignUpBusinessAsync(isolated, owner, requiresApproval);
            var period = OpenPeriod(await ReadAsync(isolated, tenantId));
            if (requiresApproval)
            {
                await ChangeTenantAsync(platform, tenantId, "approve");
                Assert.Equal(period, OpenPeriod(await ReadAsync(isolated, tenantId)));
            }
            await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
            var me = await owner.GetStringAsync("/api/me", Ct);
            Assert.DoesNotContain("periodId", me, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(period.ToString("D"), me, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Approval_creates_a_period_when_the_original_registration_left_no_owner()
    {
        using var platform = Client(factory);
        await AuthorizePlatformAsync(factory, platform);
        using var registration = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, registration, Ct);
        var pending = Tenant.CreateBusiness("Alta interrumpida", requiresApproval: true);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True(pending.RecordRegistration(account.UserId, TenantRegistrationSource.SelfService, now).IsSuccess);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ITenantRepository>().Add(pending);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        await ChangeTenantAsync(platform, pending.Id, "approve");
        var owner = await ReadAsync(factory, pending.Id);
        Assert.Equal(account.UserId, owner.UserId);
        OpenPeriod(owner);
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<Guid> BusinessAsync(HttpClient owner)
    {
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Períodos de membresía", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        return tenantId;
    }

    private static async Task<Guid> SignUpBusinessAsync(ApiFactory host, HttpClient client, bool requiresApproval)
    {
        var email = $"alta-{Guid.NewGuid():N}@example.test";
        const string timeZoneId = "America/Argentina/Buenos_Aires";
        using var requested = await AccountJourney.PostAsync(client, "/api/auth/business-signup/code",
            new { email, acceptedTerms = true, culture = "es-AR", timeZoneId }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(client, "/api/auth/business-signup/verify",
            new { email, code, acceptedTerms = true, culture = "es-AR", timeZoneId }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        await AntiforgeryAsync(client);
        using var created = await AccountJourney.PostAsync(client, "/api/auth/business-signup", new
        {
            organizationName = "Alta de organización",
            slug = $"alta-{Guid.NewGuid():N}"[..20],
            firstCompanyName = "Primera empresa",
            acceptedTerms = true,
        }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.OK, await created.Content.ReadAsStringAsync(Ct));
        var data = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(requiresApproval ? "PendingApproval" : "Active", data.GetProperty("status").GetString());
        return data.GetProperty("tenantId").GetGuid();
    }

    private static async Task AuthorizePlatformAsync(ApiFactory host, HttpClient platform)
    {
        var account = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
    }

    private static async Task ChangeTenantAsync(HttpClient platform, Guid tenantId, string action)
    {
        var path = $"/api/platform/tenants/{tenantId}";
        var detail = await platform.GetFromJsonAsync<JsonElement>(path, Ct);
        using var response = await PlatformJourney.PostAsync(platform, $"{path}/{action}",
            new { version = detail.GetProperty("version").GetUInt32(), reason = "Revisión de la organización" }, Ct);
        await SavedVersion.ReadAsync(response, Ct);
    }

    private static async Task<uint> ChangeStatusAsync(HttpClient owner, Guid memberId, uint version, bool isActive)
    {
        using var saved = await owner.PutAsJsonAsync($"/api/users/{memberId}/status", new { isActive, version }, Ct);
        return await SavedVersion.ReadAsync(saved, Ct);
    }

    private static async Task RemoveAsync(HttpClient owner, Member member)
    {
        using var response = await owner.DeleteAsync($"/api/users/{member.Id}?version={member.Version}", Ct);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task AntiforgeryAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/external/google/antiforgery", Ct);
        client.DefaultRequestHeaders.Remove("RequestVerificationToken");
        client.DefaultRequestHeaders.Add("RequestVerificationToken", token.GetProperty("requestToken").GetString());
    }

    private async Task<string> TokenAsync(Guid tenantId, Guid invitationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var payload = await (from invitation in context.Invitations
                             where invitation.Id == invitationId
                             join message in context.OutboxMessages on invitation.OutboxMessageId equals message.Id
                             select message.EncryptedPayload).SingleAsync(Ct);
        var email = JsonSerializer.Deserialize<EmailMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(payload))!;
        return Regex.Match(email.TextBody, "/invitacion#(?<token>[A-Za-z0-9_-]+)").Groups["token"].Value;
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient client, string token) =>
        AccountJourney.PostAsync(client, "/api/invitations/accept", new { token, acceptedTerms = true }, Ct);

    private static async Task<Member> ReadAsync(ApiFactory host, Guid tenantId, Guid? memberId = null)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var members = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.AsNoTracking();
        return memberId is { } id ? await members.SingleAsync(row => row.Id == id, Ct) : await members.SingleAsync(Ct);
    }

    private static Guid OpenPeriod(Member member)
    {
        Assert.Equal(MemberStatus.Active, member.Status);
        Assert.NotNull(member.PeriodId);
        Assert.NotEqual(Guid.Empty, member.PeriodId.Value);
        return member.PeriodId.Value;
    }

    private static void AssertClosed(Member member)
    {
        Assert.Equal(MemberStatus.Removed, member.Status);
        Assert.Null(member.PeriodId);
    }

    /// <summary>Recibe los avisos de la transacción sin leer de nuevo la membresía, que ya perdió su período.</summary>
    private sealed class EndRecorder : IMembershipEndParticipant
    {
        private readonly ConcurrentQueue<MembershipEndContext> events = new();

        public Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
        {
            events.Enqueue(context);
            return Task.CompletedTask;
        }

        internal void AssertEnded(Member before, MemberRemovalReason? reason = null)
        {
            var ended = Assert.Single(events, row => row.TenantId == before.TenantId && row.MemberId == before.Id);
            Assert.Equal(before.Status == MemberStatus.Invited ? null : before.UserId, ended.UserId);
            Assert.Equal(before.PeriodId, ended.PeriodId);
            Assert.Equal(reason, ended.Reason);
        }
    }
}
