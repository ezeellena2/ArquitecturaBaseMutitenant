using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// El registro horario y quien cierra una invitación vencida reclaman a la vez su vencimiento, sin esperarse. Se lo queda siempre uno:
/// si ninguno lo registrara, la vuelta siguiente lo haría con la persona ya sin sus empresas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationExpiryClaimTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Whoever_is_closing_the_invitation_claims_its_expiry_while_a_failed_attempt_is_still_open()
    {
        var (tenantId, invitationId) = await ExpiredInvitationAsync();

        await InTransactionAsync(tenantId, async closing =>
        {
            await closing.LockAsync(invitationId, Ct);
            await InTransactionAsync(tenantId, async hourly =>
            {
                Assert.Empty(await hourly.ClaimUnrecordedExpiriesAsync([invitationId], Ct));
                Assert.Equal([invitationId], await closing.ClaimUnrecordedExpiriesAsync([invitationId], Ct));
            });
        });
    }

    [Fact]
    public async Task The_first_to_claim_an_expiry_keeps_it_until_its_transaction_ends()
    {
        var (tenantId, invitationId) = await ExpiredInvitationAsync();

        await InTransactionAsync(tenantId, async first =>
        {
            Assert.Equal([invitationId], await first.ClaimUnrecordedExpiriesAsync([invitationId], Ct));
            await InTransactionAsync(tenantId, async second =>
                Assert.Empty(await second.ClaimUnrecordedExpiriesAsync([invitationId], Ct)));
        });

        // Terminó sin registrarlo: queda para el que sigue.
        await InTransactionAsync(tenantId, async next =>
            Assert.Equal([invitationId], await next.ClaimUnrecordedExpiriesAsync([invitationId], Ct)));
    }

    private async Task InTransactionAsync(Guid tenantId, Func<IInvitationRepository, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await work(scope.ServiceProvider.GetRequiredService<IInvitationRepository>());
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    /// <summary>Una invitación que venció ayer sin aceptarse y cuyo vencimiento nadie registró todavía.</summary>
    private async Task<(Guid TenantId, Guid InvitationId)> ExpiredInvitationAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var ownerId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña", "es-AR", "UTC", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, new AccountJourney(ownerId, Mail()), "Reclama vencimientos", Ct);
        var member = Member.Invite();
        var issuedAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-8);
        var invitation = Invitation.Issue(member.Id, ownerId, InvitationIdentity.ForEmail(Mail()), InvitationChannel.Email,
            $"hash-{Guid.NewGuid():N}", issuedAtUtc, TimeSpan.FromDays(7));
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IMemberRepository>().Add(member);
            services.GetRequiredService<IInvitationRepository>().Add(invitation);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (tenantId, invitation.Id);

        static Email Mail() => Email.Create($"vencimiento-{Guid.NewGuid():N}@example.test").Value;
    }
}
