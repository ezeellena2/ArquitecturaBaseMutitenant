using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El cierre viene del historial de Jira. Una edición posterior no cambia de episodio.</summary>
public sealed class HelpdeskIncidentReconciliationTests
{
    private static readonly DateTime Start = new(2026, 12, 31, 11, 0, 0, DateTimeKind.Utc);
    private static readonly HelpdeskTicketTarget Target = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private static readonly HelpdeskStatusChange Done = new("11", HelpdeskRequestStatus.Resolved, Start);
    private static readonly HelpdeskStatusChange Open = new("12", HelpdeskRequestStatus.InProgress, Start.AddMinutes(1));
    private static readonly HelpdeskStatusChange Again = new("13", HelpdeskRequestStatus.Resolved, Start.AddMinutes(2));

    [Fact]
    public void Only_the_last_transition_to_done_counts_even_if_the_ticket_was_edited_later()
    {
        var ticket = new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "42", "SOP-1",
            Start.AddDays(8), HelpdeskRequestStatus.Resolved);
        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, [], [Done, Open, Again], true);
        var last = HelpdeskIncidentHistory.Read(Target, "42", ticket, page);
        Assert.NotNull(last);
        Assert.True(last.Closed);
        Assert.Equal(Again.OccurredAtUtc, last.ClosedAtUtc);
        Assert.NotNull(last.Resolution);
        var edited = page with { History = [Done, Open, Again, Again with { Id = "14", OccurredAtUtc = Start.AddHours(1) }] };
        Assert.Equal(last.Resolution, HelpdeskIncidentHistory.Read(Target, "42", ticket, edited)?.Resolution);
        Assert.NotEqual(last.Resolution, HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { History = [Done] })?.Resolution);
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { Complete = false }));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { History = [] }));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { History = [Done, Open] }));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { History = [Again, Done] }));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket, page with { History = [Done, Done] }));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "42", ticket with { UpdatedAtUtc = Start }, page));
        Assert.Null(HelpdeskIncidentHistory.Read(Target, "44", ticket, page));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTenantContext tenant = new() { TenantId = Target.OrganizationId };
    private readonly List<HelpdeskStatusChange> history = [Done];
    private readonly List<HelpdeskComment> comments = [];
    private HelpdeskIncidentDispatch pending = new(Target, null, Guid.CreateVersion7(), 2, Start.AddMinutes(4),
        null, null, null, null, false);
    private bool enabled = true;
    private bool complete = true;
    private bool lostTransition;
    private bool stale;
    private readonly HashSet<Guid> reopenReservations = [];
    private bool lostComment;
    private bool hideReceipt;
    private bool closedAgain;
    private bool revoke;
    private bool ambiguous;
    private bool loseReservation;
    private bool disableAtStart;
    private int finds, transitions, posts, reads, observations, starts, confirmed;
    private DateTime? observed;

    [Fact]
    public async Task Lost_transition_and_comment_receipts_are_reconciled_without_repeating_either_write()
    {
        lostTransition = lostComment = true;
        await RunAsync();
        if (confirmed == 0) await RunAsync();
        Assert.Equal(1, confirmed);
        Assert.Equal(1, finds);
        Assert.Equal(1, transitions);
        Assert.Equal(1, posts);
        Assert.Equal(1, starts);
        Assert.True(reads >= 3);
        Assert.Equal(Start, observed);
    }

    [Fact]
    public async Task An_uncertain_comment_is_read_only_until_its_own_receipt_is_visible()
    {
        lostComment = hideReceipt = true;
        await RunAsync();
        Assert.True(pending.CheckOnly);
        Assert.Equal(0, confirmed);
        var receipt = Assert.Single(comments);
        comments.Add(receipt with { JoinReceipt = true, Id = "31" });
        comments.Add(receipt with { MessageId = Guid.NewGuid(), Id = "32" });
        await RunAsync();
        Assert.Equal(0, confirmed);
        hideReceipt = false;
        comments.Add(receipt with { Id = "33" });
        await RunAsync();
        Assert.Equal(0, confirmed);
        comments.RemoveAt(comments.Count - 1);
        await RunAsync();
        Assert.Equal(1, confirmed);
        Assert.Equal(1, posts);
        Assert.Equal(1, starts);
        Assert.Equal(1, transitions);
    }

    [Fact]
    public async Task A_new_resolution_while_reopening_does_not_receive_the_previous_comment()
    {
        closedAgain = true;
        await RunAsync();
        Assert.Equal(1, transitions);
        Assert.Equal(0, starts);
        Assert.Equal(0, posts);
        Assert.Equal(0, confirmed);
    }

    [Fact]
    public async Task No_action_after_revocation_during_the_read()
    {
        revoke = true;
        await RunAsync();
        Assert.Equal(1, reads);
        Assert.Equal(0, observations);
        Assert.Equal(0, transitions + posts);
    }

    [Fact]
    public async Task Incomplete_history_or_an_ambiguous_link_never_causes_a_write()
    {
        ambiguous = true;
        await RunAsync();
        Assert.Equal(0, reads);
        ambiguous = false;
        complete = false;
        await RunAsync();
        Assert.Equal(1, reads);
        Assert.Equal(0, observations + transitions + posts);
    }

    [Fact]
    public async Task Platform_and_foreign_organizations_cannot_use_the_incident()
    {
        tenant.TenantId = null;
        await RunAsync();
        tenant.TenantId = Guid.CreateVersion7();
        await RunAsync();
        Assert.Equal(0, finds + reads + transitions + posts);
    }

    [Fact]
    public async Task A_new_closure_during_the_local_reservation_invalidates_the_old_transition()
    {
        await RunAsync(replacedDuringObservation: true);
        Assert.Equal(1, observations);
        Assert.Equal(0, transitions + posts);
    }

    [Fact]
    public async Task Pending_acknowledgment_must_not_hide_a_later_closure()
    {
        lostComment = hideReceipt = true;
        await RunAsync();
        var oldMessage = pending.MessageId;
        Assert.True(pending.CheckOnly);
        history.Add(Again);
        lostComment = false;
        await RunAsync();
        Assert.Equal(Again.OccurredAtUtc, observed);
        Assert.NotEqual(oldMessage, pending.MessageId);
        Assert.Equal(2, transitions);
        Assert.Equal(2, posts);
        Assert.Equal(1, confirmed);
    }

    [Fact]
    public async Task No_new_comment_if_the_first_copy_already_reserved_it()
    {
        loseReservation = true;
        await RunAsync();
        Assert.Equal(1, starts);
        Assert.Equal(0, posts);
        Assert.Equal(0, confirmed);
    }

    [Fact]
    public async Task A_disabled_module_after_reserving_the_comment_cannot_send()
    {
        disableAtStart = true;
        await RunAsync();
        Assert.Equal(1, starts);
        Assert.Equal(0, posts);
        Assert.Equal(0, confirmed);
    }

    [Fact]
    public async Task Stale_done_after_a_lost_receipt_does_not_repeat_the_transition()
    {
        lostTransition = stale = true;
        await RunAsync();
        await RunAsync();
        Assert.Equal(1, transitions);
        Assert.Equal(0, posts);
        stale = false;
        history.Add(Open);
        await RunAsync();
        Assert.Equal(1, transitions);
        Assert.Equal(1, posts);
        Assert.Equal(1, confirmed);
    }

    private async Task RunAsync(bool replacedDuringObservation = false)
    {
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ =>
                Task.FromResult<TenantRow?>(new(tenant.RequiredTenantId, TenantKind.Business, TenantStatus.Active, "Sur")),
        });
        var features = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = _ => Task.FromResult(enabled),
        });
        var guard = new HelpdeskSyncGuard(tenant, tenants, features, new(true, false));
        var tickets = InterfaceStub.Of<IHelpdeskTicketClient>(new()
        {
            [nameof(IHelpdeskTicketClient.FindAsync)] = args =>
            {
                finds++;
                Assert.Equal(Target, args[0]);
                return Task.FromResult(ambiguous ? new HelpdeskTicketResult(HelpdeskTicketOutcome.Ambiguous)
                    : new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "42"));
            },
            [nameof(IHelpdeskTicketClient.ReadAsync)] = args =>
            {
                Assert.Equal(Target, args[0]);
                Assert.Equal("42", args[1]);
                return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "42", "SOP-1",
                    Start.AddHours(1), history[^1].Status));
            },
        });
        var step = new HelpdeskIncidentReconciliationStep(Dispatch(replacedDuringObservation), guard, tickets,
            Client(), InterfaceStub.Of<IHelpdeskPlatformIncidentClient>([]), new(true, false), TimeProvider.System, NullLogger<HelpdeskIncidentReconciliationStep>.Instance);
        Assert.True((await step.ExecuteAsync(Target.RequestId, Ct)).IsSuccess);
    }

    private IHelpdeskIncidentDispatchService Dispatch(bool replace) => InterfaceStub.Of<IHelpdeskIncidentDispatchService>(new()
    {
        [nameof(IHelpdeskIncidentDispatchService.ClaimAsync)] = _ => Work(),
        [nameof(IHelpdeskIncidentDispatchService.ObserveAsync)] = args =>
        {
            observations++;
            if (args[2] is Guid resolution)
            {
                observed = (DateTime?)args[3];
                if (resolution != pending.ReopenedResolution)
                    pending = pending with
                    {
                        JiraId = (string)args[1]!,
                        Resolution = resolution,
                        ClosedAtUtc = observed,
                        ReopenedResolution = resolution,
                        MessageId = Guid.NewGuid(),
                        CheckOnly = false,
                    };
            }
            if (replace) history.AddRange([Open, Again]);
            return Work();
        },
        [nameof(IHelpdeskIncidentDispatchService.BeginReopenAsync)] = _ =>
            Task.FromResult(Result.Success(reopenReservations.Add(pending.MessageId!.Value))),
        [nameof(IHelpdeskIncidentDispatchService.BeginCommentAsync)] = _ =>
        {
            starts++;
            Assert.False(pending.CheckOnly);
            if (loseReservation) return Task.FromResult(Result.Success<HelpdeskIncidentDispatch?>(null));
            if (disableAtStart) enabled = false;
            var winner = Work();
            pending = pending with { CheckOnly = true };
            return winner;
        },
        [nameof(IHelpdeskIncidentDispatchService.FinishAsync)] = args =>
        {
            if (args[1] is true) confirmed++;
            return Task.FromResult(Result.Success());
        },
    });

    private Task<Result<HelpdeskIncidentDispatch?>> Work() =>
        Task.FromResult(Result.Success<HelpdeskIncidentDispatch?>(pending));

    private IHelpdeskConversationClient Client() => InterfaceStub.Of<IHelpdeskConversationClient>(new()
    {
        [nameof(IHelpdeskConversationClient.ReadConversationAsync)] = _ =>
        {
            reads++;
            if (revoke) enabled = false;
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
                comments.Where(c => !hideReceipt || c.Id != "30").ToArray(), history.ToArray(), complete));
        },
        [nameof(IHelpdeskConversationClient.ReopenAsync)] = args =>
        {
            Assert.Equal(pending.MessageId, args[2]);
            Assert.Equal(HelpdeskRequestStatus.Resolved, history[^1].Status);
            transitions++;
            if (!stale) history.Add(transitions == 1 ? Open : Open with { Id = "14", OccurredAtUtc = Start.AddMinutes(3) });
            if (closedAgain) history.Add(Again);
            return Task.FromResult(new HelpdeskTicketResult(lostTransition ? HelpdeskTicketOutcome.Uncertain : HelpdeskTicketOutcome.Linked));
        },
        [nameof(IHelpdeskConversationClient.CommentAsync)] = args =>
        {
            Assert.True(pending.CheckOnly);
            Assert.Equal(pending.MessageId, args[2]);
            Assert.Equal(HelpdeskTexts.Get("Helpdesk.IncidentRecurred", CultureInfo.CurrentUICulture), args[3]);
            posts++;
            comments.Add(new("30", null, Start.AddMinutes(5), Start.AddMinutes(5), pending.MessageId));
            return Task.FromResult(lostComment ? new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain)
                : new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "30"));
        },
    });
}
