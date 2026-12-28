using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

public sealed partial class ScheduledJobOutcomeTests
{
    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(true, 0, false)]
    [InlineData(false, 3, false)]
    [InlineData(true, 3, false)]
    [InlineData(false, 3, true)]
    [InlineData(true, 3, true)]
    public async Task Disabled_processing_and_a_mismatched_key_ring_report_every_handover(bool enabled, int count, bool fail)
    {
        var pending = Enumerable.Range(0, count).Select(index =>
            new WhatsAppTemplateAccountRow(Guid.NewGuid(), $"account-{index}", []) { OrganizationId = Guid.NewGuid() }).ToArray();
        var handed = new List<Guid>();
        await using var services = Services()
            .AddSingleton(Options.Create(new WhatsAppOptions { ProcessInboundInBackground = enabled }))
            .AddSingleton(InterfaceStub.Of<IKeyRingReadiness>(new()
            {
                [nameof(IKeyRingReadiness.MatchesAsync)] = _ => Task.FromResult(false),
            }))
            .AddSingleton(InterfaceStub.Of<IWhatsAppChannelReader>(new()
            {
                [nameof(IWhatsAppChannelReader.ListOrganizationsWithMissingTemplatesAsync)] =
                    _ => Task.FromResult<IReadOnlyList<Guid>>([]),
                [nameof(IWhatsAppChannelReader.ListPendingTemplateAccountsAsync)] =
                    _ => Task.FromResult<IReadOnlyList<WhatsAppTemplateAccountRow>>(pending),
            }))
            .AddSingleton(InterfaceStub.Of<IWhatsAppTemplateSyncTriggerService>(new()
            {
                [nameof(IWhatsAppTemplateSyncTriggerService.RequestAsync)] = args =>
                {
                    handed.Add((Guid)args[0]!);
                    return Task.FromResult(fail && handed.Count == 2
                        ? Result.Failure(Error.Failure("Test.Queue.Failure", "Failure"))
                        : Result.Success());
                },
            })).BuildServiceProvider();

        var result = await ActivatorUtilities.CreateInstance<WhatsAppTemplateSyncJob>(services).RunAsync(Ct);
        Assert.Equal(pending.Select(row => row.ChannelId), handed);
        var reason = enabled ? JobRunReason.KeyRingMismatch : JobRunReason.ProcessingDisabled;
        Assert.Equal(fail
            ? new ScheduledJobResult(JobRunOutcome.Partial, JobRunReason.HandOverFailed, 1, Affected: count - 1)
            : new ScheduledJobResult(JobRunOutcome.Skipped, reason, Affected: count), result);
    }

    [Fact]
    public async Task One_failed_flow_cleanup_does_not_prevent_clearing_other_offers()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var batches = 0;
        await using var services = Services().AddSingleton(InterfaceStub.Of<IWhatsAppFlowReplyService>(new()
        {
            [nameof(IWhatsAppFlowReplyService.ListOrganizationsWithExpiredOffersAsync)] =
                _ => Task.FromResult(Result.Success<IReadOnlyList<Guid>>(ids)),
            [nameof(IWhatsAppFlowReplyService.ClearExpiredOffersAsync)] = _ =>
                ++batches == 2 ? throw new IOException() : Task.FromResult(Result.Success(new RetentionBatch(2, null))),
        })).BuildServiceProvider();

        AssertPartial(await ActivatorUtilities.CreateInstance<WhatsAppFlowSessionCleanupJob>(services).RunAsync(Ct), 4);
        Assert.Equal(3, batches);
    }
}
