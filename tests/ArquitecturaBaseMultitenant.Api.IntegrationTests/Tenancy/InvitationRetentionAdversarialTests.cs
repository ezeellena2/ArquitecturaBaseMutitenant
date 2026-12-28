using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Revisión adversarial de la B2 (ADR 0062): una invitación cerrada se borra a los 30 días, salvo la última de cada
/// destino, en cada organización. Una organización suspendida o cerrada sigue guardando el correo de quien invitó: la
/// retención de un dato personal no depende de que la organización esté activa.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationRetentionAdversarialTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TenantStatus.Suspended)]
    [InlineData(TenantStatus.Closed)]
    public async Task Closed_invitations_of_an_organization_that_is_not_active_are_also_purged(TenantStatus status)
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var destination = Email.Create($"no-activa-{Guid.NewGuid():N}@example.test").Value;
        var (member, old) = await InviteAsync(tenantId, ownerId, null, destination);
        await RevokeAsync(tenantId, old);
        var (_, last) = await InviteAsync(tenantId, ownerId, member, destination);
        await MoveAsync(tenantId, old, issuedAtUtc: nowUtc.AddDays(-45), revokedAtUtc: nowUtc.AddDays(-40));
        await ChangeStatusAsync(tenantId, status);

        // El trabajo de fondo de todos los días, como corre en producción.
        await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(factory.Services).RunAsync(Ct);

        Assert.Equal([last], await RemainingAsync(tenantId, [old, last]));
    }

    /// <summary>
    /// Trabajos 4 y 5: el vencimiento se registra en cualquier estado de la organización, una sola vez, con su fecha y sus empresas,
    /// y recién después se purga, a los 30 días de vencida. Vale también para la que se revocó ya vencida y para lo que dejó la
    /// versión anterior, que no lo registraba al revocar.
    /// </summary>
    [Theory]
    [InlineData(TenantStatus.Suspended)]
    [InlineData(TenantStatus.Closed)]
    public async Task An_organization_that_is_not_active_records_each_expiry_once_with_its_companies_and_then_purges_it(TenantStatus status)
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var (unansweredMember, unanswered) = await InviteAsync(tenantId, ownerId, null, Mail("sin-responder"));
        var resentTo = Mail("reenviada-vencida");
        var (resentMember, replaced) = await InviteAsync(tenantId, ownerId, null, resentTo);
        await RevokeAsync(tenantId, replaced);
        var (_, resent) = await InviteAsync(tenantId, ownerId, resentMember, resentTo);
        await MoveAsync(tenantId, unanswered, issuedAtUtc: nowUtc.AddDays(-38), revokedAtUtc: null);
        await MoveAsync(tenantId, replaced, issuedAtUtc: nowUtc.AddDays(-46), revokedAtUtc: nowUtc.AddDays(-38));
        await MoveAsync(tenantId, resent, issuedAtUtc: nowUtc.AddDays(-38), revokedAtUtc: null);
        await JoinCompanyAsync(tenantId, "Delta S.A.", unansweredMember, resentMember);
        await ChangeStatusAsync(tenantId, status);
        Guid[] all = [unanswered, replaced, resent];

        // La purga no se adelanta: hasta que su vencimiento está en la auditoría, quedan todas.
        await RunAsync<InvitationRetentionJob>();
        Assert.Equal(all, await RemainingAsync(tenantId, all));

        await DueInvitations.RecordAsync(factory.Services, Ct);
        await DueInvitations.RecordAsync(factory.Services, Ct);
        await AssertRecordedOnceAsync();

        await RunAsync<InvitationRetentionJob>();
        Assert.Empty(await RemainingAsync(tenantId, all));
        await AssertRecordedOnceAsync();

        async Task AssertRecordedOnceAsync()
        {
            var expiries = (await AuditAsync(tenantId)).Where(row => row.EntityType == nameof(Invitation)
                && row.Changes.Contains(AuditChangeKeys.ExpiredInvitationStatus, StringComparison.Ordinal)).ToArray();
            Assert.Equal(all.Order(), expiries.Select(row => row.EntityId).Order());
            Assert.All(expiries, row =>
            {
                Assert.Equal((AuditActorKind.System, "Delta S.A."), (row.ActorKind, row.CompanyName));
                var expiredAtUtc = nowUtc.AddDays(row.EntityId == replaced ? -39 : -31);
                Assert.InRange(row.OccurredAtUtc, expiredAtUtc.AddMilliseconds(-1), expiredAtUtc.AddMilliseconds(1));
                Assert.EndsWith("•••@example.test", row.AffectedDisplayName, StringComparison.Ordinal);
            });
        }
    }

    private Task<ScheduledJobResult> RunAsync<TJob>() where TJob : IScheduledJob =>
        ActivatorUtilities.CreateInstance<TJob>(factory.Services).RunAsync(Ct);

    private static Email Mail(string name) => Email.Create($"{name}-{Guid.NewGuid():N}@example.test").Value;

    private async Task JoinCompanyAsync(Guid tenantId, string name, params Guid[] memberIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var company = Company.Create(name, null, "America/Argentina/Buenos_Aires").Value;
            var context = services.GetRequiredService<ApplicationDbContext>();
            context.Add(company);
            foreach (var memberId in memberIds) context.Add(CompanyMembership.Create(company.Id, memberId).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<IReadOnlyList<OrganizationAuditRow>> AuditAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return (await scope.ServiceProvider.GetRequiredService<IOrganizationAuditReader>().ListAsync(
            new ListOrganizationAuditRequest { Period = "all", Limit = CursorRequest.MaxLimit }, null, null, Ct)).Items;
    }

    private DateTime Now() => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private async Task<(Guid TenantId, Guid OwnerId)> OrganizationAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var ownerId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña", "es-AR",
                "America/Argentina/Buenos_Aires", work)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory,
            new AccountJourney(ownerId, Email.Create($"duena-{Guid.NewGuid():N}@example.test").Value),
            $"Retención no activa {Guid.NewGuid():N}", Ct);
        return (tenantId, ownerId);
    }

    private async Task ChangeStatusAsync(Guid tenantId, TenantStatus status)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var tenant = (await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!;
            var suspended = tenant.Suspend();
            if (suspended.IsFailure || status == TenantStatus.Suspended) return suspended;
            return tenant.Close();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task<(Guid MemberId, Guid InvitationId)> InviteAsync(Guid tenantId, Guid inviterId, Guid? memberId,
        Email destination)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var invitationId = Guid.Empty;
        var invitedMemberId = memberId ?? Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var members = services.GetRequiredService<IMemberRepository>();
            var member = memberId is { } id ? await members.GetByIdAsync(id, ct) : null;
            if (member is null)
            {
                member = Member.Invite();
                members.Add(member);
            }

            var invitation = Invitation.Issue(member.Id, inviterId, InvitationIdentity.ForEmail(destination),
                InvitationChannel.Email, $"hash-{Guid.NewGuid():N}", Now(), TimeSpan.FromDays(7));
            services.GetRequiredService<IInvitationRepository>().Add(invitation);
            invitedMemberId = member.Id;
            invitationId = invitation.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return (invitedMemberId, invitationId);
    }

    private async Task RevokeAsync(Guid tenantId, Guid invitationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            (await services.GetRequiredService<IInvitationRepository>().GetByIdAsync(invitationId, ct))!.Revoke(Now()),
            CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task MoveAsync(Guid tenantId, Guid invitationId, DateTime issuedAtUtc, DateTime? revokedAtUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Equal(1, await services.GetRequiredService<ApplicationDbContext>().Invitations
            .Where(invitation => invitation.Id == invitationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(invitation => invitation.IssuedAtUtc, issuedAtUtc)
                .SetProperty(invitation => invitation.ExpiresAtUtc, issuedAtUtc.AddDays(7))
                .SetProperty(invitation => invitation.RevokedAtUtc, revokedAtUtc), Ct));
    }

    private async Task<Guid[]> RemainingAsync(Guid tenantId, Guid[] invitationIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var remaining = await services.GetRequiredService<ApplicationDbContext>().Invitations.AsNoTracking()
            .Where(invitation => invitationIds.Contains(invitation.Id)).Select(invitation => invitation.Id)
            .ToArrayAsync(Ct);
        return [.. invitationIds.Where(remaining.Contains)];
    }
}
