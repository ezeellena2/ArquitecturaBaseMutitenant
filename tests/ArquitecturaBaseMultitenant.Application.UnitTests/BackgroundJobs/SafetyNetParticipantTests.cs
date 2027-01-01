using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

/// <summary>
/// Quien vuelve a dejar los avisos al arrancar una copia recorre todas las páginas. Si algo falla, sigue con lo demás y lo dice al final: con la
/// base cortada hay que repetir la vuelta, y una falla callada dejaría avisos sin reponer.
/// </summary>
public sealed class SafetyNetParticipantTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cut_in_one_organization_does_not_stop_the_others_and_comes_out_at_the_end()
    {
        Guid[] organizations = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        var second = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        var asked = new List<(Guid Organization, DateTime? After)>();
        var current = Guid.Empty;
        await using var services = new ServiceCollection()
            .AddSingleton(InterfaceStub.Of<ITenantScope>(new()
            {
                [nameof(ITenantScope.Enter)] = arguments =>
                {
                    current = (Guid)arguments[0]!;
                    return new Lease();
                },
            }))
            .AddSingleton(InterfaceStub.Of<IInvitationRetentionRepository>(new()
            {
                [nameof(IInvitationRetentionRepository.ListOrganizationIdsWithUnrecordedExpiriesAsync)] =
                    _ => Task.FromResult<IReadOnlyList<Guid>>(organizations),
            }))
            .AddSingleton(InterfaceStub.Of<IInvitationExpiryService>(new()
            {
                [nameof(IInvitationExpiryService.RequestPendingAsync)] = arguments =>
                {
                    var after = (DateTime?)arguments[0];
                    asked.Add((current, after));
                    if (current == organizations[1]) return Task.FromException<Result<DateTime?>>(new IOException("down"));
                    return Task.FromResult(Result.Success<DateTime?>(after is null ? second : null));
                },
            }))
            .BuildServiceProvider();
        var participant = new InvitationExpirySafetyNetParticipant(
            new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance), TimeProvider.System,
            NullLogger<InvitationExpirySafetyNetParticipant>.Instance);

        await Assert.ThrowsAsync<IOException>(() => participant.RunAsync(startedAtUtc: null, Ct));

        Assert.Equal([(organizations[0], null), (organizations[1], null), (organizations[2], null), (organizations[0], second), (organizations[2], second)], asked);
    }

    [Fact]
    public async Task A_cut_in_the_deletions_does_not_stop_the_retained_copies_and_comes_out_at_the_end()
    {
        var next = new RetentionCursor(new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc), Guid.CreateVersion7());
        var asked = new List<(AccountDeletionStage Stage, RetentionCursor? After)>();
        await using var services = new ServiceCollection()
            .AddSingleton(InterfaceStub.Of<IAccountDeletionTriggerService>(new()
            {
                [nameof(IAccountDeletionTriggerService.RequestPendingAsync)] = arguments =>
                {
                    var (stage, after) = ((AccountDeletionStage)arguments[0]!, (RetentionCursor?)arguments[1]);
                    asked.Add((stage, after));
                    return stage == AccountDeletionStage.Account && after is not null
                        ? Task.FromException<Result<RetentionCursor?>>(new IOException("down"))
                        : Task.FromResult(Result.Success(after is null ? next : null));
                },
            }))
            .BuildServiceProvider();
        var participant = new AccountDeletionSafetyNetParticipant(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
            NullLogger<AccountDeletionSafetyNetParticipant>.Instance);

        await Assert.ThrowsAsync<IOException>(() => participant.RunAsync(startedAtUtc: null, Ct));

        Assert.Equal([(AccountDeletionStage.Account, null), (AccountDeletionStage.RetainedCopies, null), (AccountDeletionStage.Account, next),
            (AccountDeletionStage.RetainedCopies, next)], asked);
    }

    /// <summary>Los borrados que nadie está haciendo: la base cortó a un dueño y los demás igual vuelven a pedirse.</summary>
    [Fact]
    public async Task A_cut_in_the_files_of_one_organization_does_not_stop_the_others_and_comes_out_at_the_end()
    {
        Guid[] organizations = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        var asked = new List<Guid?>();
        var journals = new List<string>();
        Guid? current = null;
        await using var services = new ServiceCollection()
            .AddSingleton(InterfaceStub.Of<ITenantScope>(new()
            {
                [nameof(ITenantScope.Enter)] = arguments =>
                {
                    current = (Guid)arguments[0]!;
                    return new Lease(() => current = null);
                },
            }))
            .AddSingleton(InterfaceStub.Of<IStoredFileCleanupReader>(new()
            {
                [nameof(IStoredFileCleanupReader.FindReleasedFileOwnersAsync)] =
                    _ => Task.FromResult(new ReleasedFileOwnersRow(organizations, PlatformDue: true)),
            }))
            .AddSingleton(InterfaceStub.Of<IStoredFileCleanupService>(new()
            {
                [nameof(IStoredFileCleanupService.RequeueReleasedPageAsync)] = _ =>
                {
                    asked.Add(current);
                    return current == organizations[0] ? Task.FromException<Result<int>>(new IOException("down")) : Task.FromResult(Result.Success(0));
                },
            }))
            .BuildServiceProvider();
        var job = new StoredFileSafetyNetJob(
            new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance),
            InterfaceStub.Of<IFileStoreMaintenance>(new()
            {
                [nameof(IFileStoreMaintenance.ReadUnconfirmedFilePagesAsync)] = _ => AsyncEnumerable.Empty<IReadOnlyList<UnconfirmedFile>>(),
                [nameof(IFileStoreMaintenance.ListUnconfirmedAsync)] = arguments =>
                {
                    journals.Add((string)arguments[0]!);
                    return Task.FromResult<IReadOnlyList<string>>([]);
                },
                [nameof(IFileStoreMaintenance.DiscardInterruptedAsync)] = _ => Task.CompletedTask,
            }), InterfaceStub.Of<IFileStore>([]), TimeProvider.System, NullLogger<StoredFileSafetyNetJob>.Instance);

        await Assert.ThrowsAsync<IOException>(() => new StoredFileSafetyNetParticipant(job).RunAsync(startedAtUtc: null, Ct));

        Assert.Equal([null, organizations[0], organizations[1]], asked);

        asked.Clear();
        var scheduled = await job.RunAsync(Ct);
        Assert.Equal(new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.ScopesFailed, 1, Affected: 0), scheduled);
        Assert.Equal([null, organizations[0], organizations[1]], asked);
        Assert.Equal(["upload-block"], journals);
    }

    private sealed class Lease(Action? release = null) : IDisposable
    {
        public void Dispose() => release?.Invoke();
    }
}
