using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

/// <summary>La falla de una organización o de un tipo de dato deja una corrida parcial sin impedir las demás limpiezas.</summary>
public sealed partial class ScheduledJobOutcomeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IServiceCollection Services() => new ServiceCollection()
        .AddLogging()
        .AddSingleton(TimeProvider.System)
        .AddScoped<TenantContext>()
        .AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>())
        .AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantContext>())
        .AddSingleton<TenantJobRunner>();

    private static Task<Result<T>> Failure<T>() => Task.FromResult(Result.Failure<T>(Error.Failure("Test.Job.Failure", "Failure")));

    private static void AssertPartial(ScheduledJobResult result, long affected) =>
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, Affected: affected), result);

    [Fact]
    public async Task Only_full_batches_continue_and_global_and_local_counters_are_both_counted()
    {
        var global = new Queue<int>([1000, 7]);
        var local = new Queue<int>([1000, 3]);
        await using var services = Services()
            .AddSingleton(InterfaceStub.Of<IWindowQuotaCounterRepository>(new()
            {
                [nameof(IWindowQuotaCounterRepository.ListOrganizationsWithExpiredAsync)] =
                    _ => Task.FromResult<IReadOnlyList<Guid>>([Guid.NewGuid()]),
            }))
            .AddSingleton(InterfaceStub.Of<IRateLimitService>(new()
            {
                [nameof(IRateLimitService.CleanupExpiredAsync)] = _ => Task.FromResult(Result.Success(global.Dequeue())),
                [nameof(IRateLimitService.DeleteTenantExpiredBatchAsync)] = _ => Task.FromResult(Result.Success(local.Dequeue())),
            })).BuildServiceProvider();

        var result = await ActivatorUtilities.CreateInstance<RateLimitCounterCleanupJob>(services).RunAsync(Ct);
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Completed, Affected: 2010), result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unavailable_history_does_not_prevent_work_or_share_the_job_scope(bool unavailableAtStart)
    {
        var scopes = new List<Guid>();
        var calls = 0;
        var services = Services().AddScoped<IScheduledJobRunService>(_ =>
        {
            var id = Guid.NewGuid();
            return InterfaceStub.Of<IScheduledJobRunService>(new()
            {
                [nameof(IScheduledJobRunService.StartAsync)] = _ =>
                {
                    scopes.Add(id);
                    return unavailableAtStart ? throw new IOException() : Task.FromResult(Result.Success(1L));
                },
                [nameof(IScheduledJobRunService.FinishAsync)] = _ =>
                {
                    scopes.Add(id);
                    throw new IOException();
                },
            });
        }).AddSingleton(InterfaceStub.Of<INotificationService>(new()
        {
            [nameof(INotificationService.CleanupExpiredReadsAsync)] = _ =>
            {
                calls++;
                return Task.FromResult(Result.Success(0));
            },
        })).AddSingleton(InterfaceStub.Of<INoticeHistoryService>(new()
        {
            [nameof(INoticeHistoryService.ListOrganizationsWithExpiredAsync)] = _ => Task.FromResult(Result.Success<IReadOnlyList<Guid>>([])),
        })).AddSingleton<TenantJobRunner>();
        services.AddScheduledJobInfrastructure();
        services.AddScheduledJob<NotificationReadCleanupJob>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ScheduledJobDispatcher>().RunAsync(NotificationReadCleanupJob.Id, Ct);
        Assert.Equal(1, calls);
        Assert.Equal(unavailableAtStart ? 1 : 2, scopes.Count);
        Assert.Equal(scopes.Count, scopes.Distinct().Count());
    }

    [Fact]
    public async Task A_failed_code_batch_still_prunes_sessions_and_audits()
    {
        await using var services = Services().AddSingleton(InterfaceStub.Of<IIdentityRetentionService>(new()
        {
            [nameof(IIdentityRetentionService.PurgeLoginCodesAsync)] = _ => Failure<int>(),
            [nameof(IIdentityRetentionService.PurgeLoginAuditsAsync)] = _ => Task.FromResult(Result.Success(new RetentionBatch(1, null))),
            [nameof(IIdentityRetentionService.PruneSessionsAsync)] = _ => Task.FromResult(Result.Success(new OpenIddictPruneTranche(2, 3, null))),
            [nameof(IIdentityRetentionService.PurgeMessageQuotaBucketsAsync)] = _ => Task.FromResult(Result.Success(0)),
            [nameof(IIdentityRetentionService.PurgeClosedBrowserSessionsAsync)] = _ => Task.FromResult(Result.Success(0)),
            [nameof(IIdentityRetentionService.PurgeCancelTicketsAsync)] = _ => Task.FromResult(Result.Success(0)),
        })).BuildServiceProvider();

        AssertPartial(await ActivatorUtilities.CreateInstance<IdentityRetentionJob>(services).RunAsync(Ct), 6);
    }

    [Fact]
    public async Task Purging_closed_invitations_continues_after_a_failed_organization()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var calls = 0;
        await using var services = Services().AddSingleton(InterfaceStub.Of<IInvitationRetentionService>(new()
        {
            [nameof(IInvitationRetentionService.ListOrganizationsWithExpiredClosedAsync)] =
                _ => Task.FromResult(Result.Success<IReadOnlyList<Guid>>(ids)),
            [nameof(IInvitationRetentionService.PurgeClosedAsync)] = _ =>
                ++calls == 2 ? Failure<RetentionBatch>() : Task.FromResult(Result.Success(new RetentionBatch(1, null))),
            [nameof(IInvitationRetentionService.ListExpiredAsync)] = _ => Task.FromResult(Result.Success(new ExpiredInvitationPage([], null))),
        })).BuildServiceProvider();

        AssertPartial(await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(services).RunAsync(Ct), 2);
        Assert.Equal(3, calls);
    }
}
