using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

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
            .Select(_ => EnqueueTest("email", "old-sent", nowUtc.AddDays(-35)))
            .ToArray();
        foreach (var item in oldSentBatch) item.MarkSent(nowUtc.AddDays(-34));

        var oldCancelled = EnqueueTest("email", "old-cancelled", nowUtc.AddDays(-31));
        Assert.True(oldCancelled.TryWithdraw(nowUtc.AddDays(-31)));

        var oldUncertain = EnqueueTest("email", "old-uncertain", nowUtc.AddDays(-31));
        var oldFailedTerminal = EnqueueTest("email", "old-failed-terminal", nowUtc.AddDays(-31));

        // Creada hace 40 días pero enviada hace 29: todavía no cumple el plazo.
        var createdOldSentRecent = EnqueueTest("email", "sent-recent", nowUtc.AddDays(-40));
        createdOldSentRecent.MarkSent(nowUtc.AddDays(-29));

        var recentCancelled = EnqueueTest("email", "recent-cancelled", nowUtc.AddDays(-29));
        Assert.True(recentCancelled.TryWithdraw(nowUtc.AddDays(-29)));

        var oldPending = EnqueueTest("email", "old-pending", nowUtc.AddDays(-60));
        var oldRetriableFailed = EnqueueTest("email", "old-retriable", nowUtc.AddDays(-60));
        var oldLeased = EnqueueTest("email", "old-leased", nowUtc.AddDays(-60));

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
                SET "Status" = 'Uncertain', "NextAttemptAtUtc" = NULL, "LeaseId" = NULL, "ClosedAtUtc" = {nowUtc.AddDays(-31)}
                WHERE "Id" = {oldUncertain.Id};
                UPDATE platform."OutboxMessages"
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = 'Delivery.Rejected', "LeaseId" = NULL,
                    "ClosedAtUtc" = {nowUtc.AddDays(-31)}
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
            var plan = await service.PlanExpiredBatchAsync(null, Ct);
            Assert.True(plan.IsSuccess);
            Assert.Equal(100, plan.Value.Items.Count);
            Assert.Equal(new RetentionCursor(plan.Value.Items[^1].ClosedAtUtc, plan.Value.Items[^1].Id), plan.Value.Next);
        }

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        var deleted = await worker.PurgeOnceAsync(Ct);
        Assert.True(deleted >= 108);
        Assert.Equal(0, await worker.PurgeOnceAsync(Ct));

        await using var verify = host.Services.CreateAsyncScope();
        var readDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] mustBeDeleted = [.. oldSentBatch.Select(x => x.Id), oldCancelled.Id, oldUncertain.Id, oldFailedTerminal.Id];
        Guid[] mustSurvive = [createdOldSentRecent.Id, recentCancelled.Id, oldPending.Id, oldRetriableFailed.Id, oldLeased.Id];

        Assert.Equal(0, await readDb.OutboxMessages.AsNoTracking().CountAsync(x => mustBeDeleted.Contains(x.Id), Ct));
        var survivors = await readDb.OutboxMessages.AsNoTracking().Where(x => mustSurvive.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(Ct);
        Assert.Equal(mustSurvive.Order(), survivors.Order());
    }

    /// <summary>
    /// Los 30 días cuentan desde el cierre: lo que quedó «Sin confirmar» o falló hace poco no se purga porque se encoló hace más.
    /// Lo que cerró una versión anterior no guarda esa hora y cuenta desde el envío o, sin envío, desde lo último entre el alta y
    /// el vencimiento. La selección, el bloqueo y el borrado dicen lo mismo.
    /// </summary>
    [Fact]
    public async Task The_thirty_days_count_from_when_a_message_closed_and_not_from_when_it_was_enqueued()
    {
        await using var host = fixture.Factory.WithWebHostBuilder(_ => { });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var createdAtUtc = nowUtc.AddDays(-40);
        var lateUncertain = Uncertain(Enqueue(createdAtUtc.AddDays(1)), nowUtc.AddDays(-5));
        var oldUncertain = Uncertain(Enqueue(createdAtUtc.AddDays(1)), nowUtc.AddDays(-31));
        var legacyLate = Enqueue(nowUtc.AddDays(-5));
        var legacyOld = Enqueue(nowUtc.AddDays(-35));
        var legacySent = Sent(Enqueue(nowUtc.AddDays(5)), nowUtc.AddDays(-31));
        Guid[] legacy = [legacyLate.Id, legacyOld.Id, legacySent.Id];
        Guid[] kept = [lateUncertain.Id, legacyLate.Id];
        Guid[] expired = [oldUncertain.Id, legacyOld.Id, legacySent.Id];
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange(lateUncertain, oldUncertain, legacyLate, legacyOld, legacySent);
            return Task.CompletedTask;
        }, Ct);
        await using (var scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE platform."OutboxMessages" SET "ClosedAtUtc" = NULL,
                    "Status" = CASE WHEN "SentAtUtc" IS NULL THEN 'Uncertain' ELSE "Status" END, "NextAttemptAtUtc" = NULL
                WHERE "Id" = ANY({legacy})
                """, Ct);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var retention = scope.ServiceProvider.GetRequiredService<IOutboxRetentionService>();
            Assert.Equal(0, (await retention.PurgeBatchAsync(kept, Ct)).Value);
            Assert.Equal(0, await PurgeFunctionAsync(kept, nowUtc.AddDays(-30)));
        }
        Assert.True(await ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services).PurgeOnceAsync(Ct) >= expired.Length);

        await using var check = host.Services.CreateAsyncScope();
        Guid[] all = [.. kept, .. expired];
        var left = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(row => all.Contains(row.Id)).ToDictionaryAsync(row => row.Id, Ct);
        Assert.Equal(kept.Order(), left.Keys.Order());
        // Conservarlo no es reintentarlo: lo que no se sabe si salió no vuelve a la cola.
        Assert.All(left.Values, row => Assert.Equal((OutboxStatus.Uncertain, (DateTime?)null), (row.Status, row.NextAttemptAtUtc)));

        OutboxMessage Enqueue(DateTime discardAfterUtc) =>
            OutboxMessage.Enqueue("email", "closing", createdAtUtc, discardAfterUtc: discardAfterUtc);

        static OutboxMessage Uncertain(OutboxMessage message, DateTime closedAtUtc)
        {
            var lease = Guid.NewGuid();
            Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, message.CreatedAtUtc, TimeSpan.FromMinutes(1), 3));
            Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Uncertain, null, "Email.Smtp.Timeout", closedAtUtc, TimeSpan.FromSeconds(30), 3));
            return message;
        }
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
        var orgOutbox = EnqueueTest("email", "org-invite-failed", oldAtUtc);
        var opOutbox = EnqueueTest("email", "op-invite-failed", oldAtUtc);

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
                SET "Status" = 'Failed', "NextAttemptAtUtc" = NULL, "LastErrorCode" = 'Bounce', "ClosedAtUtc" = {oldAtUtc}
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

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        await worker.PurgeOnceAsync(Ct);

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

        await worker.PurgeOnceAsync(Ct);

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

        var okOutbox = EnqueueTest("email", "ok", nowUtc.AddDays(-40), tenantId: tenantId);
        okOutbox.MarkSent(nowUtc.AddDays(-39));
        probe.TargetOrganizationId = tenantId;
        probe.FailOrganizationConsolidation = true;

        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(okOutbox);
            return Task.CompletedTask;
        }, Ct);

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        Assert.Equal(0, await worker.PurgeOnceAsync(Ct));
        Assert.Equal(1, await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.AsNoTracking().CountAsync(x => x.Id == okOutbox.Id, Ct));

        probe.FailOrganizationConsolidation = false;
        Assert.True(await worker.PurgeOnceAsync(Ct) >= 1);
        Assert.Equal(["org:" + tenantId, "global"], probe.Calls);
        Assert.Equal(0, await host.Services.CreateAsyncScope().ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.AsNoTracking().CountAsync(x => x.Id == okOutbox.Id, Ct));
    }

    [Fact]
    public async Task An_organization_that_cannot_consolidate_retains_only_its_rows_and_does_not_hold_back_the_next_batch()
    {
        var participant = new OrganizationRowsParticipant { FailingOrganizationId = Guid.CreateVersion7(), WorkingOrganizationId = Guid.CreateVersion7() };
        var sent = new LargestIdList();
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IOutboxRetentionParticipant>(participant);
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sent));
        }));
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        // Las de la organización que falla son las más viejas y llenan el primer lote entero, y algunas más.
        var failing = Enumerable.Range(0, 105)
            .Select(_ => Sent(EnqueueTest("email", "failing", nowUtc.AddDays(-60), tenantId: participant.FailingOrganizationId), nowUtc.AddDays(-59)))
            .ToArray();
        var working = Enumerable.Range(0, 3)
            .Select(_ => Sent(EnqueueTest("email", "working", nowUtc.AddDays(-40), tenantId: participant.WorkingOrganizationId), nowUtc.AddDays(-39)))
            .ToArray();
        var platform = Enumerable.Range(0, 2)
            .Select(_ => Sent(EnqueueTest("email", "platform", nowUtc.AddDays(-40)), nowUtc.AddDays(-39)))
            .ToArray();
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange([.. failing, .. working, .. platform]);
            return Task.CompletedTask;
        }, Ct);

        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        var result = await worker.RunAsync(Ct);
        Assert.Equal(JobRunOutcome.Partial, result.Outcome);
        Assert.Equal(1, result.FailedScopes);
        Assert.True(result.Affected >= working.Length + platform.Length);
        // Lo retenido queda atrás del cursor: ninguna consulta de la vuelta lleva más ids que los de un lote.
        Assert.InRange(sent.Largest, 1, 100);

        Guid[] failingIds = [.. failing.Select(row => row.Id)];
        Guid[] othersIds = [.. working.Select(row => row.Id), .. platform.Select(row => row.Id)];
        await using (var check = host.Services.CreateAsyncScope())
        {
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await db.OutboxMessages.AsNoTracking().CountAsync(row => othersIds.Contains(row.Id), Ct));
            Assert.Equal(failing.Length, await db.OutboxMessages.AsNoTracking().CountAsync(row => failingIds.Contains(row.Id), Ct));
        }
        // Una organización que falló no se reintenta en la misma vuelta: el segundo lote retiene sus filas sin volver a probar.
        Assert.Equal(1, participant.FailedAttempts);
        Assert.Contains(participant.WorkingOrganizationId, participant.Consolidated);

        // Cuando vuelve a poder consolidar (acá, sin nada que consolidar), la vuelta siguiente borra lo que había retenido.
        participant.FailingOrganizationId = Guid.Empty;
        await worker.PurgeOnceAsync(Ct);
        await using var verify = host.Services.CreateAsyncScope();
        Assert.Equal(0, await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .CountAsync(row => failingIds.Contains(row.Id), Ct));
    }

    [Fact]
    public async Task The_purge_skips_a_row_locked_by_another_transaction_without_waiting_for_it()
    {
        await using var host = fixture.Factory.WithWebHostBuilder(_ => { });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var locked = Sent(EnqueueTest("email", "locked", nowUtc.AddDays(-40)), nowUtc.AddDays(-39));
        var free = Sent(EnqueueTest("email", "free", nowUtc.AddDays(-40)), nowUtc.AddDays(-39));
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange(locked, free);
            return Task.CompletedTask;
        }, Ct);

        await using (var lockConnection = new NpgsqlConnection(fixture.Factory.ConnectionString))
        {
            await lockConnection.OpenAsync(Ct);
            await using var lockTransaction = await lockConnection.BeginTransactionAsync(Ct);
            await using (var lockRow = new NpgsqlCommand("""
                SELECT "Id" FROM platform."OutboxMessages" WHERE "Id" = @id FOR UPDATE
                """, lockConnection, lockTransaction))
            {
                lockRow.Parameters.AddWithValue("id", locked.Id);
                Assert.Equal(locked.Id, await lockRow.ExecuteScalarAsync(Ct));
            }

            // Con la fila tomada por otra transacción, la purga no la espera: borra la otra y sigue.
            await using var scope = host.Services.CreateAsyncScope();
            var purged = await scope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                .PurgeBatchAsync([locked.Id, free.Id], Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
            Assert.Equal(1, purged.Value);
            await lockTransaction.RollbackAsync(Ct);
        }

        await using (var check = host.Services.CreateAsyncScope())
        {
            var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal([locked.Id], await db.OutboxMessages.AsNoTracking()
                .Where(row => row.Id == locked.Id || row.Id == free.Id).Select(row => row.Id).ToArrayAsync(Ct));
        }
        await using var retry = host.Services.CreateAsyncScope();
        Assert.Equal(1, (await retry.ServiceProvider.GetRequiredService<IOutboxRetentionService>().PurgeBatchAsync([locked.Id], Ct)).Value);
    }

    /// <summary>
    /// Entre el bloqueo del lote y el borrado puede aparecer una invitación que usa un envío: la función no lo borra, y la purga
    /// informa solo lo que de verdad borró.
    /// </summary>
    [Fact]
    public async Task The_purge_reports_only_what_the_retention_function_really_deleted()
    {
        var late = new LateOperatorInvitation(fixture.Factory.AdminConnectionString);
        await using var host = fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IOutboxRetentionParticipant>(late)));
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var needed = Sent(EnqueueTest("email", "needed", nowUtc.AddDays(-40)), nowUtc.AddDays(-39));
        var free = Sent(EnqueueTest("email", "free", nowUtc.AddDays(-40)), nowUtc.AddDays(-39));
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            var invited = ApplicationUser.Create("Operadora", "es-AR", "America/Argentina/Buenos_Aires").Value;
            invited.InvitePlatformOperator(nowUtc.AddDays(7));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Users.Add(invited);
            db.OutboxMessages.AddRange(needed, free);
            (late.AccountId, late.MessageId) = (invited.Id, needed.Id);
            return Task.CompletedTask;
        }, Ct);

        await using var scope = host.Services.CreateAsyncScope();
        var purged = await scope.ServiceProvider.GetRequiredService<IOutboxRetentionService>().PurgeBatchAsync([needed.Id, free.Id], Ct);

        Assert.Equal(1, purged.Value);
        Assert.Equal((1, 0), (await CountAsync(host.Services, [needed.Id]), await CountAsync(host.Services, [free.Id])));
    }

    [Fact]
    public async Task A_batch_that_another_transaction_holds_whole_does_not_end_the_purge_and_the_next_run_retries_it()
    {
        await using var host = fixture.Factory.WithWebHostBuilder(_ => { });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        // Lo más viejo de la cola llena un lote entero (100) y lo tiene tomado otra transacción; lo que sigue está libre.
        var held = Enumerable.Range(0, 100)
            .Select(_ => Sent(EnqueueTest("email", "held", nowUtc.AddDays(-4000)), nowUtc.AddDays(-3999)))
            .ToArray();
        var free = Enumerable.Range(0, 2)
            .Select(_ => Sent(EnqueueTest("email", "free", nowUtc.AddDays(-40)), nowUtc.AddDays(-39)))
            .ToArray();
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange([.. held, .. free]);
            return Task.CompletedTask;
        }, Ct);
        Guid[] heldIds = [.. held.Select(row => row.Id)];
        Guid[] freeIds = [.. free.Select(row => row.Id)];
        var worker = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);

        await using (var lockConnection = new NpgsqlConnection(fixture.Factory.ConnectionString))
        {
            await lockConnection.OpenAsync(Ct);
            await using var lockTransaction = await lockConnection.BeginTransactionAsync(Ct);
            await using (var lockRows = new NpgsqlCommand("""
                SELECT count(*) FROM (SELECT "Id" FROM platform."OutboxMessages" WHERE "Id" = ANY(@ids) FOR UPDATE) AS held
                """, lockConnection, lockTransaction))
            {
                lockRows.Parameters.AddWithValue("ids", heldIds);
                Assert.Equal((long)held.Length, await lockRows.ExecuteScalarAsync(Ct));
            }

            await worker.PurgeOnceAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Equal((held.Length, 0), (await CountAsync(host.Services, heldIds), await CountAsync(host.Services, freeIds)));
            await lockTransaction.RollbackAsync(Ct);
        }

        // La exclusión dura solo esa vuelta: la siguiente toma lo que había quedado.
        await worker.PurgeOnceAsync(Ct);
        Assert.Equal(0, await CountAsync(host.Services, heldIds));
    }

    [Fact]
    public async Task The_runtime_role_deletes_outbox_rows_only_through_the_retention_function()
    {
        await using var host = fixture.Factory.WithWebHostBuilder(_ => { });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var pending = EnqueueTest("email", "pending", nowUtc.AddDays(-60));
        var sent = Sent(EnqueueTest("email", "sent", nowUtc.AddDays(-60)), nowUtc.AddDays(-59));
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange(pending, sent);
            return Task.CompletedTask;
        }, Ct);

        await using var connection = new NpgsqlConnection(fixture.Factory.ConnectionString);
        await connection.OpenAsync(Ct);
        // La Api no tiene DELETE sobre la cola: un borrado directo se niega.
        await using (var delete = new NpgsqlCommand("""DELETE FROM platform."OutboxMessages" WHERE "Id" = @id""", connection))
        {
            delete.Parameters.AddWithValue("id", sent.Id);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(Ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
        // La función de la retención vuelve a exigir sus condiciones: aunque se le pida con un corte en el futuro, no borra lo
        // que la cola todavía tiene que mandar.
        Assert.Equal(1, await PurgeFunctionAsync([pending.Id, sent.Id], nowUtc.AddDays(1)));
        Assert.Equal((1, 0), (await CountAsync(host.Services, [pending.Id]), await CountAsync(host.Services, [sent.Id])));
    }

    [Fact]
    public async Task Two_concurrent_purges_during_version_coexistence_clean_expired_rows_without_failing()
    {
        await using var host = fixture.Factory.WithWebHostBuilder(_ => { });
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expired = Enumerable.Range(0, 40)
            .Select(_ => Sent(EnqueueTest("email", "concurrent", nowUtc.AddDays(-50)), nowUtc.AddDays(-49)))
            .ToArray();
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AddRange(expired);
            return Task.CompletedTask;
        }, Ct);

        var first = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        var second = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        await Task.WhenAll(first.RunAsync(Ct), second.RunAsync(Ct));

        Guid[] ids = [.. expired.Select(row => row.Id)];
        Assert.Equal(0, await CountAsync(host.Services, ids));
    }

    [Fact]
    public async Task A_batch_that_fails_does_not_block_the_next_scheduled_run_from_purging_expired_rows()
    {
        var failures = new FailingPlans { Remaining = 1 };
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var original = services.Last(descriptor => descriptor.ServiceType == typeof(IOutboxRetentionService));
            services.Remove(original);
            services.AddScoped<IOutboxRetentionService>(provider => new FailingPlanRetentionService(
                (IOutboxRetentionService)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!), failures));
        }));
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expired = Sent(EnqueueTest("email", "retry-after-fail", nowUtc.AddDays(-45)), nowUtc.AddDays(-44));
        await OutboxPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(expired);
            return Task.CompletedTask;
        }, Ct);

        var first = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        var second = ActivatorUtilities.CreateInstance<OutboxRetentionJob>(host.Services);
        var stopped = await first.RunAsync(Ct);
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, Affected: 0), stopped);
        Assert.Equal(0, failures.Remaining);
        Assert.Equal(1, await CountAsync(host.Services, [expired.Id]));

        await second.RunAsync(Ct);
        Assert.Equal(0, await CountAsync(host.Services, [expired.Id]));
    }

    private sealed class FailingPlans
    {
        public int Remaining { get; set; }
    }

    /// <summary>La retención de siempre, salvo los primeros planes, que devuelven una falla (por ejemplo, la base no respondió).</summary>
    private sealed class FailingPlanRetentionService(IOutboxRetentionService inner, FailingPlans failures) : IOutboxRetentionService
    {
        public Task<Result<OutboxRetentionPlan>> PlanExpiredBatchAsync(RetentionCursor? after, CancellationToken cancellationToken)
        {
            if (failures.Remaining <= 0) return inner.PlanExpiredBatchAsync(after, cancellationToken);
            failures.Remaining--;
            return Task.FromResult(Result.Failure<OutboxRetentionPlan>(Error.Failure("Test.OutboxRetention.Unavailable", "Simulated failure.")));
        }

        public Task<Result> ConsolidateOrganizationBatchAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> items,
            CancellationToken cancellationToken) => inner.ConsolidateOrganizationBatchAsync(organizationId, items, cancellationToken);

        public Task<Result<int>> PurgeBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
            inner.PurgeBatchAsync(ids, cancellationToken);
    }

    private static OutboxMessage Sent(OutboxMessage message, DateTime sentAtUtc)
    {
        message.MarkSent(sentAtUtc);
        return message;
    }

    /// <summary>La función con el rol de la Api, que es lo único con lo que puede borrar de la cola.</summary>
    private async Task<int> PurgeFunctionAsync(Guid[] ids, DateTime cutoffUtc)
    {
        await using var connection = new NpgsqlConnection(fixture.Factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var purge = new NpgsqlCommand("SELECT platform.purge_outbox_messages(@ids, @cutoff)", connection);
        purge.Parameters.AddWithValue("ids", ids);
        purge.Parameters.AddWithValue("cutoff", cutoffUtc);
        return (int)(await purge.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<int> CountAsync(IServiceProvider services, Guid[] ids)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .CountAsync(row => ids.Contains(row.Id), Ct);
    }

    /// <summary>El mapa de fila a organización por <c>TenantId</c>, con una organización que no puede consolidar.</summary>
    private sealed class OrganizationRowsParticipant : IOutboxRetentionParticipant
    {
        public Guid FailingOrganizationId { get; set; }
        public Guid WorkingOrganizationId { get; init; }
        public int FailedAttempts { get; private set; }
        public List<Guid> Consolidated { get; } = [];

        public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<OutboxRetentionOrganization>>([.. batch
                .Where(item => item.TenantId is { } organizationId
                    && (organizationId == WorkingOrganizationId || organizationId == FailingOrganizationId))
                .GroupBy(item => item.TenantId!.Value)
                .Select(group => new OutboxRetentionOrganization(group.Key, [.. group.Select(item => item.Id)]))]);

        public Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
        {
            if (organizationId == FailingOrganizationId)
            {
                FailedAttempts++;
                throw new InvalidOperationException("Simulated tenant consolidation failure");
            }
            Assert.All(batch, item => Assert.Equal(organizationId, item.TenantId));
            Consolidated.Add(organizationId);
            return Task.CompletedTask;
        }

        public Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>La lista de ids más larga que viajó en una consulta sobre la cola.</summary>
    private sealed class LargestIdList : DbCommandInterceptor
    {
        public int Largest { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("OutboxMessages", StringComparison.Ordinal))
                Largest = command.Parameters.Cast<DbParameter>().Select(parameter => parameter.Value).OfType<Guid[]>()
                    .Select(ids => ids.Length).Append(Largest).Max();
            return new(result);
        }
    }

    /// <summary>Mientras la purga consolida, con el lote ya bloqueado, otra copia anota que una invitación usa uno de los envíos.</summary>
    private sealed class LateOperatorInvitation(string connectionString) : IOutboxRetentionParticipant
    {
        public Guid AccountId { get; set; }
        public Guid MessageId { get; set; }

        public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch,
            CancellationToken ct) => Task.FromResult<IReadOnlyList<OutboxRetentionOrganization>>([]);

        public Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
            Task.CompletedTask;

        public async Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(ct);
            await using var attach = new NpgsqlCommand("""
                UPDATE identity."AspNetUsers" SET "OperatorInvitationOutboxMessageId" = @message WHERE "Id" = @account
                """, connection);
            attach.Parameters.AddWithValue("message", MessageId);
            attach.Parameters.AddWithValue("account", AccountId);
            Assert.Equal(1, await attach.ExecuteNonQueryAsync(ct));
        }
    }

    private static OutboxMessage EnqueueTest(string channel, string payload, DateTime createdAtUtc, Guid? tenantId = null) =>
        OutboxMessage.Enqueue(channel, payload, createdAtUtc, discardAfterUtc: createdAtUtc.AddDays(3650), tenantId: tenantId);

    private sealed class ProbeParticipant : IOutboxRetentionParticipant
    {
        public Guid TargetOrganizationId { get; set; }
        public bool FailOrganizationConsolidation { get; set; }
        public List<string> Calls { get; } = [];

        public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<OutboxRetentionOrganization>>(batch.Any(i => i.TenantId == TargetOrganizationId)
                ? [new(TargetOrganizationId, [.. batch.Where(i => i.TenantId == TargetOrganizationId).Select(i => i.Id)])]
                : []);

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
