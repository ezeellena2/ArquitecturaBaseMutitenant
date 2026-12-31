using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>El permiso de Empresa se traslada una vez al vínculo mínimo de Internos, sin copiar Mensajes.</summary>
public sealed partial class WhatsAppConversationLinkTests
{
    [Theory]
    [InlineData("revoke")]
    [InlineData("phone")]
    [InlineData("rejoin")]
    [InlineData("race")]
    public async Task A_private_grant_follows_the_first_internal_message_and_never_recovers_after_a_cut(string cut)
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, org) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        connected.EnsureSuccessStatusCode();
        using var employee = WhatsAppAttentionJourney.Client(host);
        var user = (await AccountJourney.RegisterAsync(host, employee, Ct)).UserId;
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, org, user, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var methodId = await VerifyPhoneAsync(user, phone);
        var allowed = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Guid period = default;
        await WithinOrganizationAsync(org, async (_, db) =>
        {
            var member = await db.Members.SingleAsync(row => row.Id == memberId, Ct);
            period = member.PeriodId!.Value;
            var method = await db.LoginMethods.SingleAsync(row => row.Id == methodId, Ct);
            db.Set<WhatsAppMemberAssistantAccess>().Add(WhatsAppMemberAssistantAccess.Allow(user, period, method, "v1", allowed));
        });

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        if (cut == "race")
        {
            await WithinOrganizationAsync(org, async (services, db) =>
            {
                await services.GetRequiredService<IWhatsAppAssistantAccessRepository>().RevokeAsync(user, period, Ct);
                await db.SaveChangesAsync(Ct);
                Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(x => x.UserId == user, Ct));
            }, rollback: true);
            await WithinOrganizationAsync(org, async (_, db) =>
                Assert.True(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(x => x.UserId == user, Ct)));
            await Task.WhenAll(
                WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Consulta simultánea", Ct),
                WithinOrganizationAsync(org, (services, _) =>
                    services.GetRequiredService<IWhatsAppAssistantAccessRepository>().RevokeAsync(user, period, Ct)));
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Segunda entrada", Ct);
            await WithinOrganizationAsync(org, async (_, db) =>
            {
                var link = await db.Set<WhatsAppConversationLink>().SingleAsync(x => x.AccountId == user, Ct);
                Assert.Null(link.AssistantAllowedAtUtc);
                Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(x => x.UserId == user, Ct));
            });
            return;
        }
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Primera consulta", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Otra consulta", Ct);
        Guid chat = default;
        await WithinOrganizationAsync(org, async (services, db) =>
        {
            var link = await db.Set<WhatsAppConversationLink>().AsNoTracking().SingleAsync(x => x.AccountId == user, Ct);
            Assert.Equal(WhatsAppConversationLinkState.Unlinked, link.State);
            Assert.Null(link.LastMessagePreview);
            Assert.False(await db.Set<WhatsAppLinkedMessage>().AnyAsync(x => x.LinkId == link.Id, Ct));
            Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(x => x.UserId == user, Ct));
            chat = link.ChatId;
            var current = await services.GetRequiredService<IWhatsAppAssistantAccessReader>().FindAsync(chat, Ct);
            Assert.NotNull(current);
            Assert.Equal((org, user, methodId, period), (current.Grant.TenantId, current.Grant.UserId, current.Grant.PhoneId, current.Grant.PeriodId));
            Assert.Equal(allowed.Ticks / 10, current.Grant.AllowedAtUtc.Ticks / 10);
        });
        if (cut == "phone")
        {
            using var next = WhatsAppAttentionJourney.Client(host);
            var replacement = await AccountJourney.RegisterAsync(host, next, Ct);
            await MovePhoneAsync(user, replacement.UserId, phone);
        }
        else if (cut == "rejoin")
        {
            await WithinOrganizationAsync(org, async (services, db) =>
            {
                var member = await db.Members.SingleAsync(x => x.Id == memberId, Ct);
                var end = new MembershipEndContext(org, memberId, period, user, null);
                Assert.True(member.Remove().IsSuccess);
                foreach (var participant in services.GetServices<IMembershipEndParticipant>())
                    await participant.OnEndedAsync(end, Ct);
                Assert.True(member.PrepareForInvitation().IsSuccess);
                Assert.True(member.Activate(allowed).IsSuccess);
                Assert.NotEqual(period, member.PeriodId);
            });
        }
        else
        {
            await WithinOrganizationAsync(org, (services, _) =>
                services.GetRequiredService<IWhatsAppAssistantAccessRepository>().RevokeAsync(user, period, Ct));
        }
        await WithinOrganizationAsync(org, async (services, db) =>
        {
            Assert.Null(await services.GetRequiredService<IWhatsAppAssistantAccessReader>().FindAsync(chat, Ct));
            if (cut != "phone")
                Assert.Null((await db.Set<WhatsAppConversationLink>().SingleAsync(x => x.ChatId == chat, Ct)).AssistantAllowedAtUtc);
        });
    }

    private async Task WithinOrganizationAsync(Guid org, Func<IServiceProvider, ApplicationDbContext, Task> work, bool rollback = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var context = services.GetRequiredService<ITenantScope>().Enter(org);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await work(services, services.GetRequiredService<ApplicationDbContext>());
            return rollback ? Result.Failure(WhatsAppErrors.LinkNotFound) : Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(rollback, result.IsFailure);
        if (rollback) Assert.Equal(WhatsAppErrors.LinkNotFound, result.Error);
    }
}
