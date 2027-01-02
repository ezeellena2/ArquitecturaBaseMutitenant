using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La red diaria no depende de la cantidad de organizaciones y no permite limpiar tras una lectura incompleta.</summary>
public sealed class HelpdeskReconcileTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime Now = new(2026, 12, 29, 1, 0, 0, DateTimeKind.Utc);
    private readonly HelpdeskTicketTarget first = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private readonly HelpdeskTicketTarget other = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private readonly Queue<HelpdeskTicketChanges> pages = new();
    private readonly List<string?> visited = [];
    private readonly List<string> scheduled = [];
    private readonly List<bool> cleanup = [];
    private IHelpdeskClassificationSettlement? costs;
    private IHelpdeskIncidentAutomation? incidents;

    [Fact]
    public async Task No_remote_calls_without_any_link_and_cleanup_always_runs()
    {
        Assert.Equal(JobRunOutcome.Completed, (await RunAsync(linked: false)).Outcome);
        Assert.Equal(JobRunOutcome.Partial, (await RunAsync(installed: false)).Outcome);
        Assert.Empty(visited);
        Assert.Equal([true, false], cleanup);
    }

    [Fact]
    public async Task One_search_per_installation_visits_short_pages_and_only_queues_differences()
    {
        Page("A", new(first, "1", Now.AddMinutes(-1)), new(other, "2", Now));
        Page("B", new HelpdeskTicketChange(first, "3", Now));
        Page(null, new HelpdeskTicketChange(first, "9", Now));
        var result = await RunAsync();
        Assert.Equal(JobRunOutcome.Completed, result.Outcome);
        Assert.Equal(2L, result.Affected);
        Assert.Equal([null, "A", "B"], visited);
        Assert.Equal(["2", "3"], scheduled);
        Assert.Equal([true], cleanup);
    }

    [Fact]
    public async Task A_ticket_that_is_not_a_request_does_not_stop_the_others()
    {
        Page(null, new(default, "9", Now.AddMinutes(-1)), new(other, "2", Now));
        Assert.Equal(JobRunOutcome.Completed, (await RunAsync()).Outcome);
        Assert.Equal(["2"], scheduled);
        // A un pedido vinculado le quitaron las etiquetas: se relee solo ese, que queda para revisar.
        Page(null, new(default, "1", Now), new(other, "2", Now));
        Assert.Equal(JobRunOutcome.Completed, (await RunAsync()).Outcome);
        Assert.Equal(["2", "1", "2"], scheduled);
        Assert.Equal([true, true], cleanup);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("empty")]
    [InlineData("failure")]
    [InlineData("replayed")]
    [InlineData("earlier")]
    [InlineData("future")]
    [InlineData("another")]
    public async Task Discontinuity_or_invalid_target_protects_closed_links(string reason)
    {
        Page("A", new HelpdeskTicketChange(first, "1", Now.AddMinutes(-1)));
        if (reason == "cycle")
        {
            Page("B", new HelpdeskTicketChange(other, "2", Now));
            Page("A", new HelpdeskTicketChange(first, "3", Now));
        }
        else if (reason == "empty") Page("B");
        else if (reason == "failure") pages.Enqueue(new(HelpdeskTicketOutcome.Unavailable, []));
        else if (reason == "replayed") Page(null, new HelpdeskTicketChange(first, "1", Now));
        else if (reason == "earlier") Page(null, new HelpdeskTicketChange(other, "2", Now.AddMinutes(-3)));
        else if (reason == "future") Page(null, new HelpdeskTicketChange(other, "2", Now.AddHours(1)));
        else Page(null, new HelpdeskTicketChange(first, "2", Now));
        var result = await RunAsync();
        Assert.Equal(JobRunOutcome.Partial, result.Outcome);
        Assert.True(result.HasPendingWork);
        Assert.Equal([false], cleanup);
        Assert.DoesNotContain("3", scheduled);
    }

    [Theory]
    [InlineData(0, false, false, JobRunOutcome.Completed, false)]
    [InlineData(0, false, true, JobRunOutcome.Partial, true)]
    [InlineData(0, true, true, JobRunOutcome.Partial, true)]
    [InlineData(1, false, true, JobRunOutcome.Partial, true)]
    public async Task Costs_left_for_tomorrow_are_reported_and_never_hold_the_cleanup(int failures, bool outOfTime, bool pending,
        JobRunOutcome expected, bool hasPending)
    {
        costs = InterfaceStub.Of<IHelpdeskClassificationSettlement>(new()
        {
            [nameof(IHelpdeskClassificationSettlement.RunAsync)] = _ =>
                Task.FromResult(new HelpdeskClassificationSettlementResult(failures, outOfTime, pending)),
        });
        var result = await RunAsync(linked: false);
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(hasPending, result.HasPendingWork);
        Assert.Equal(failures == 0 ? null : failures, result.FailedScopes);
        Assert.Equal([true], cleanup);
    }

    [Theory]
    [InlineData(JobRunReason.ScopesFailed, 2)]
    [InlineData(JobRunReason.TimeBudgetExhausted, null)]
    public async Task Failures_left_unread_are_reported_and_never_hold_the_cleanup(JobRunReason reason, int? failed)
    {
        var reported = new List<string>();
        incidents = InterfaceStub.Of<IHelpdeskIncidentAutomation>(new()
        {
            [nameof(IHelpdeskIncidentAutomation.ReportAsync)] = args =>
            {
                reported.AddRange(((IReadOnlyList<HelpdeskTicketChange>)args[0]!).Select(change => change.JiraId));
                return Task.FromResult(Result.Success(1));
            },
            [nameof(IHelpdeskIncidentAutomation.ReconcileAsync)] = _ =>
                Task.FromResult(new ScheduledJobResult(JobRunOutcome.Partial, reason, failed, HasPendingWork: true)),
        });
        Page(null, new HelpdeskTicketChange(default, "9", Now));
        var result = await RunAsync();
        Assert.Equal(["9"], reported);
        Assert.Equal((JobRunOutcome.Partial, reason, failed, true), (result.Outcome, result.Reason, result.FailedScopes, result.HasPendingWork));
        Assert.Equal([true], cleanup);
    }

    private void Page(string? next, params HelpdeskTicketChange[] changes) =>
        pages.Enqueue(new(HelpdeskTicketOutcome.Linked, changes, next));

    private Task<ScheduledJobResult> RunAsync(bool linked = true, bool installed = true)
    {
        var client = InterfaceStub.Of<IHelpdeskTicketClient>(new()
        {
            [nameof(IHelpdeskTicketClient.ChangesAsync)] = args =>
            {
                visited.Add((string?)args[0]);
                return Task.FromResult(pages.Dequeue());
            },
        });
        var repository = InterfaceStub.Of<IHelpdeskSyncRepository>(new()
        {
            [nameof(IHelpdeskSyncRepository.HasLinksAsync)] = _ => Task.FromResult(linked),
            [nameof(IHelpdeskSyncRepository.ListLinksAsync)] = args =>
            {
                var ids = (string[])args[0]!;
                return Task.FromResult<IReadOnlyList<HelpdeskLinkedTicket>>(ids.Where(id => id != "9")
                    .Select(id => new HelpdeskLinkedTicket(id, id == "2" ? other : first, Now.AddMinutes(-1))).ToList());
            },
        });
        var webhook = InterfaceStub.Of<IHelpdeskWebhookService>(new()
        {
            [nameof(IHelpdeskWebhookService.ScheduleRefreshAsync)] = args =>
            {
                scheduled.Add(((HelpdeskTicketChange)args[0]!).JiraId);
                return Task.FromResult(Result.Success(true));
            },
        });
        var retention = InterfaceStub.Of<IHelpdeskRetention>(new()
        {
            [nameof(IHelpdeskRetention.RunAsync)] = args =>
            {
                cleanup.Add((bool)args[0]!);
                return Task.FromResult(new ScheduledJobResult(JobRunOutcome.Completed));
            },
        });
        var service = new HelpdeskReconcileService(new HelpdeskTicketIssuer(client), repository, webhook,
            new HelpdeskAvailability(installed, false), new FakeTimeProvider(new DateTimeOffset(Now)),
            NullLogger<HelpdeskReconcileService>.Instance, incidents);
        return new HelpdeskDailyJob(service, retention, incidents, costs).RunAsync(Ct);
    }
}
