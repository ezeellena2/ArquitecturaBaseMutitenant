using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

[Collection(ManualJobsGroup.Name)]
public sealed class OutboxRetentionTests(ManualJobsFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Physical_purge_at_30_days_removes_only_terminal_rows_older_than_30_days()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2030, 11, 30, 12, 0, 0, TimeSpan.Zero));
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
        }));
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var oldSentBatch = Enumerable.Range(0, 105)
            .Select(_ => OutboxMessage.Enqueue("email", "old-sent", nowUtc.AddDays(-35)))
            .ToArray();
        foreach (var item in oldSentBatch) item.MarkSent(nowUtc.AddDays(-34));

        var oldCancelled = OutboxMessage.Enqueue("email", "old-cancelled", nowUtc.AddDays(-31));
        Assert.True(oldCancelled.TryWithdraw());

        var oldUncertain = OutboxMessage.Enqueue("email", "old-uncertain", nowUtc.AddDays(-31));
        var oldFailedTerminal = OutboxMessage.Enqueue("email", "old-failed-terminal", nowUtc.AddDays(-31));

        // Creada hace 40 días pero enviada hace 29 días: COALESCE(SentAtUtc, CreatedAtUtc) la conserva.
        var createdOldSentRecent = OutboxMessage.Enqueue("email", "sent-recent", nowUtc.AddDays(-40));
        createdOldSentRecent.MarkSent(nowUtc.AddDays(-29));

        var recentCancelled = OutboxMessage.Enqueue("email", "recent-cancelled", nowUtc.AddDays(-29));
        Assert.True(recentCancelled.TryWithdraw());

        var oldPending = OutboxMessage.Enqueue("email", "old-pending", nowUtc.AddDays(-60));
        var oldRetriableFailed = OutboxMessage.Enqueue("email", "old-retriable", nowUtc.AddDays(-60));
        var oldLeased = OutboxMessage.Enqueue("email", "old-leased", nowUtc.AddDays(-60));

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.OutboxMessages.AddRange(oldSentBatch);
            db.OutboxMessages.AddRange(oldCancelled, oldUncertain, oldFailedTerminal, createdOldSentRecent,
                recentCancelled, oldPending, oldRetriableFailed, oldLeased);
            return Task.CompletedTask;
        }, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlAsync($"""
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Uncertain', "NextAttemptAtUtc" = NULL, "LeaseId" = NULL
                WHERE "Id" = {oldUncertain.Id};
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = 'Delivery.Rejected', "LeaseId" = NULL
                WHERE "Id" = {oldFailedTerminal.Id};
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = {nowUtc.AddMinutes(5)}, "LastErrorCode" = 'Temp', "LeaseId" = NULL
                WHERE "Id" = {oldRetriableFailed.Id};
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LeaseId" = {Guid.NewGuid()}, "LeaseExpiresAtUtc" = {nowUtc.AddMinutes(5)}
                WHERE "Id" = {oldLeased.Id};
                """, Ct);
        }

        // Verifica que el tamaño de lote máximo sea 100 antes de drenar el resto con el worker.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOutboxRetentionService>();
            var plan = await service.PlanExpiredBatchAsync(Ct);
            Assert.True(plan.IsSuccess);
            Assert.Equal(100, plan.Value.Items.Count);
        }

        using var worker = ActivatorUtilities.CreateInstance<OutboxRetentionWorker>(host.Services);
        var deleted = await worker.RunOnceAsync(Ct);
        Assert.True(deleted >= 108);
        Assert.Equal(0, await worker.RunOnceAsync(Ct));

        await using var verify = host.Services.CreateAsyncScope();
        var readDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] mustBeDeleted = [.. oldSentBatch.Select(x => x.Id), oldCancelled.Id, oldUncertain.Id, oldFailedTerminal.Id];
        Guid[] mustSurvive = [createdOldSentRecent.Id, recentCancelled.Id, oldPending.Id, oldRetriableFailed.Id, oldLeased.Id];

        Assert.Equal(0, await readDb.OutboxMessages.AsNoTracking().CountAsync(x => mustBeDeleted.Contains(x.Id), Ct));
        var survivors = await readDb.OutboxMessages.AsNoTracking().Where(x => mustSurvive.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(Ct);
        Assert.Equal(mustSurvive.Order(), survivors.Order());
    }

    [Fact]
    public async Task Pending_organization_and_operator_invitations_prevent_purge_until_closed()
    {
        await fixture.Factory.Services.SeedDatabaseAsync(Ct);
        await using var host = OutboxPrivacyFixture.Host(fixture.Factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(fixture.Factory, owner, "InviteRetention " + Guid.NewGuid().ToString("N")[..6], Ct);
        var invitedEmail = Email.Create("org-invite-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value;
        Guid invitedUserId = Guid.Empty;
        Guid opUserId = Guid.Empty;

        await OutboxPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            invitedUserId = (await users.CreateAsync("Invitada", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var operatorResult = ApplicationUser.Create("Operadora", "es-AR", "America/Argentina/Buenos_Aires");
            Assert.True(operatorResult.IsSuccess);
            opUserId = operatorResult.Value.Id;
            operatorResult.Value.InvitePlatformOperator(nowUtc.AddDays(7));
            services.GetRequiredService<ApplicationDbContext>().Users.Add(operatorResult.Value);
        }, Ct);

        var oldAtUtc = nowUtc.AddDays(-45);
        var orgOutbox = OutboxMessage.Enqueue("email", "org-invite-failed", oldAtUtc);
        var opOutbox = OutboxMessage.Enqueue("email", "op-invite-failed", oldAtUtc);

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.OutboxMessages.AddRange(orgOutbox, opOutbox);
            return Task.CompletedTask;
        }, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlAsync($"""
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = 'Bounce'
                WHERE "Id" = ANY({new[] { orgOutbox.Id, opOutbox.Id }});
                UPDATE identity."AspNetUsers"
                SET "OperatorInvitationOutboxMessageId" = {opOutbox.Id}
                WHERE "Id" = {opUserId};
                """, Ct);
        }

        Guid invitationId = Guid.Empty;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var member = Member.Invite(invitedUserId);
                scope.ServiceProvider.GetRequiredService<IMemberRepository>().Add(member);
                // Ya vencida en reloj pero aún Status = Pending: debe seguir protegida de purga.
                var invitation = Invitation.Issue(member.Id, owner.UserId, InvitationIdentity.ForEmail(invitedEmail),
                    "email", "token-hash-" + Guid.NewGuid().ToString("N"), nowUtc.AddDays(-10), TimeSpan.FromDays(2));
                invitation.AttachOutboxMessage(orgOutbox.Id);
                invitationId = invitation.Id;
                db.Invitations.Add(invitation);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Verifica que el trigger sync_login_invitation haya propagado OutboxMessageId a identity.LoginInvitations.
        await using (var check = host.Services.CreateAsyncScope())
        {
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var syncedOutboxId = await db.Database.SqlQuery<Guid?>($"""
                SELECT "OutboxMessageId" AS "Value" FROM identity."LoginInvitations" WHERE "InvitationId" = {invitationId}
                """).SingleOrDefaultAsync(Ct);
            Assert.Equal(orgOutbox.Id, syncedOutboxId);
        }

        using var worker = ActivatorUtilities.CreateInstance<OutboxRetentionWorker>(host.Services);
        await worker.RunOnceAsync(Ct);

        await using (var check = host.Services.CreateAsyncScope())
        {
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.OutboxMessages.AsNoTracking()
                .CountAsync(x => x.Id == orgOutbox.Id || x.Id == opOutbox.Id, Ct));
        }

        // Al revocar la invitación de organización y descartar la de operador, ambas pasan a ser elegibles.
        await using (var closeScope = host.Services.CreateAsyncScope())
        {
            using var tenantScope = closeScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await closeScope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var inv = await closeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invitations
                    .SingleAsync(x => x.Id == invitationId, ct);
                Assert.True(inv.Revoke(nowUtc).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await OutboxPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var user = await services.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(x => x.Id == opUserId, ct);
            Assert.True(user.DiscardOperatorInvitation(nowUtc).IsSuccess);
        }, Ct);

        await worker.RunOnceAsync(Ct);

        await using (var verifyAfterClose = host.Services.CreateAsyncScope())
        {
            var db = verifyAfterClose.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await db.OutboxMessages.AsNoTracking()
                .CountAsync(x => x.Id == orgOutbox.Id || x.Id == opOutbox.Id, Ct));
        }
    }

    [Fact]
    public async Task Neutral_retention_participant_consolidates_before_delete_and_preserves_rows_if_org_fails()
    {
        await fixture.Factory.Services.SeedDatabaseAsync(Ct);
        var probe = new ProbeParticipant();
        await using var host = fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IOutboxRetentionParticipant>(probe)));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(fixture.Factory, owner, "Probe " + Guid.NewGuid().ToString("N")[..6], Ct);

        var okOutbox = OutboxMessage.Enqueue("email", "ok", nowUtc.AddDays(-40), tenantId: tenantId);
        okOutbox.MarkSent(nowUtc.AddDays(-39));
        probe.TargetOrganizationId = tenantId;
        probe.FailOrganizationConsolidation = true;

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(okOutbox);
            return Task.CompletedTask;
        }, Ct);

        using var worker = ActivatorUtilities.CreateInstance<OutboxRetentionWorker>(host.Services);
        Assert.Equal(0, await worker.RunOnceAsync(Ct));
        Assert.Equal(1, await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.AsNoTracking().CountAsync(x => x.Id == okOutbox.Id, Ct));

        probe.FailOrganizationConsolidation = false;
        Assert.True(await worker.RunOnceAsync(Ct) >= 1);
        Assert.Equal(["org:" + tenantId, "global"], probe.Calls);
        Assert.Equal(0, await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.AsNoTracking().CountAsync(x => x.Id == okOutbox.Id, Ct));
    }

    private sealed class ProbeParticipant : IOutboxRetentionParticipant
    {
        public Guid TargetOrganizationId { get; set; }
        public bool FailOrganizationConsolidation { get; set; }
        public List<string> Calls { get; } = [];

        public Task<IReadOnlyList<Guid>> ResolveOrganizationIdsAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(batch.Any(i => i.TenantId == TargetOrganizationId) ? [TargetOrganizationId] : []);

        public Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
        {
            if (FailOrganizationConsolidation && organizationId == TargetOrganizationId)
                throw new InvalidOperationException("Simulated tenant consolidation failure");
            if (batch.Any(i => i.TenantId == TargetOrganizationId)) Calls.Add("org:" + organizationId);
            return Task.CompletedTask;
        }

        public Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
        {
            if (batch.Any(i => i.TenantId == TargetOrganizationId)) Calls.Add("global");
            return Task.CompletedTask;
        }
    }
}
