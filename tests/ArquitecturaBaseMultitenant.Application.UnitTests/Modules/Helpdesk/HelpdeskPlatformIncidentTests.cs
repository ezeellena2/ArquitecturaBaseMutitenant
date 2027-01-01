using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Plataforma usa solo su referencia opaca. Un Jira sin red pierde los tres acuses a propósito.</summary>
public sealed class HelpdeskPlatformIncidentTests
{
    private static readonly DateTime Start = new(2026, 12, 31, 11, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Id = Guid.CreateVersion7();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTenantContext tenant = new();
    private readonly List<HelpdeskStatusChange> history = [];
    private readonly List<HelpdeskComment> receipts = [];
    private readonly List<Guid> transitions = [];
    private readonly List<string> creations = [];
    private readonly List<string> messages = [];
    private HelpdeskIncidentDispatch row = new(new HelpdeskIncidentTarget(null, Id), null, Guid.CreateVersion7(),
        1, Start, null, null, null, null, false);
    private readonly HashSet<Guid> reopenReservations = [];
    private bool visible;
    private bool ambiguous;
    private bool created;
    private int claims, confirmed;

    [Fact]
    public async Task Global_payload_is_minimal_and_two_closures_allow_only_two_reopenings_despite_lost_receipts()
    {
        var step = Step();
        await RunAsync(step);
        await RunAsync(step);
        var spanish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "en";
        var summary = spanish ? "Falla de Plataforma." : "Platform failure.";
        var reference = $"S-{Id:N}";
        Assert.Equal(JsonSerializer.Serialize(new { Reference = reference, Summary = summary }), Assert.Single(creations));
        Assert.Null(row.JiraId);
        visible = true;
        await RunAsync(step);
        Assert.Equal("42", row.JiraId);
        Assert.Equal(1, row.Occurrences);

        for (var episode = 1; episode <= 2; episode++)
        {
            var closed = Start.AddHours(episode);
            history.Add(new($"{episode}1", HelpdeskRequestStatus.Resolved, closed));
            await RunAsync(step);
            Assert.Equal(closed, row.ClosedAtUtc);
            Assert.Equal(episode - 1, transitions.Count);
            for (var occurrence = 1; occurrence <= 2; occurrence++)
            {
                row = row with { Occurrences = row.Occurrences + 1, LastOccurredAtUtc = closed.AddMinutes(occurrence) };
                await RunAsync(step);
                await RunAsync(step);
            }
            Assert.Equal(episode, confirmed);
            Assert.Equal(episode, messages.Count);
            Assert.Equal(episode, transitions.Count);
            Assert.All(messages, text => Assert.Equal(spanish ? "Volvió a pasar." : "It happened again.", text));
        }
        Assert.Equal(5, row.Occurrences);
        Assert.Single(creations);
        Assert.NotEqual(transitions[0], transitions[1]);
        Assert.Equal(transitions, receipts.Select(r => r.MessageId!.Value));
    }

    [Fact]
    public async Task No_global_dispatch_from_business_or_without_feature_or_a_unique_target()
    {
        tenant.TenantId = Guid.CreateVersion7();
        await RunAsync(Step());
        tenant.TenantId = null;
        await RunAsync(Step(false));
        Assert.Equal(0, claims);
        ambiguous = true;
        await RunAsync(Step());
        Assert.Equal(1, claims);
        Assert.Empty(creations);
        Assert.Empty(messages);
        Assert.Null(row.JiraId);
    }

    private static async Task RunAsync(HelpdeskIncidentReconciliationStep step) =>
        Assert.True((await step.ExecutePlatformAsync(Id, Ct)).IsSuccess);

    private HelpdeskIncidentReconciliationStep Step(bool enabled = true)
    {
        var availability = new HelpdeskAvailability(enabled, false);
        var guard = new HelpdeskSyncGuard(tenant, InterfaceStub.Of<ITenantReader>([]),
            InterfaceStub.Of<IPlatformTenantFeatureAvailability>([]), availability);
        return new(Dispatch(), guard, InterfaceStub.Of<IHelpdeskTicketClient>([]),
            InterfaceStub.Of<IHelpdeskConversationClient>([]), Platform(), availability,
            TimeProvider.System, NullLogger<HelpdeskIncidentReconciliationStep>.Instance);
    }

    private IHelpdeskIncidentDispatchService Dispatch() => InterfaceStub.Of<IHelpdeskIncidentDispatchService>(new()
    {
        [nameof(IHelpdeskIncidentDispatchService.ClaimPlatformAsync)] = _ =>
        {
            claims++;
            row = row with { AttemptId = Guid.CreateVersion7() };
            return Work(row);
        },
        [nameof(IHelpdeskIncidentDispatchService.BeginCreateAsync)] = _ =>
        {
            var first = !created;
            created = true;
            return Task.FromResult(Result.Success(first));
        },
        [nameof(IHelpdeskIncidentDispatchService.ObserveAsync)] = args =>
        {
            row = row with { JiraId = (string)args[1]!, ClosedAtUtc = (DateTime?)args[3] };
            if (args[2] is Guid episode && row.ReopenedResolution != episode && row.LastOccurredAtUtc > row.ClosedAtUtc)
                row = row with { Resolution = episode, ReopenedResolution = episode, MessageId = Guid.CreateVersion7() };
            return Work(row.MessageId.HasValue ? row : null);
        },
        [nameof(IHelpdeskIncidentDispatchService.BeginReopenAsync)] = _ =>
            Task.FromResult(Result.Success(reopenReservations.Add(row.MessageId!.Value))),
        [nameof(IHelpdeskIncidentDispatchService.BeginCommentAsync)] = _ =>
        {
            Assert.False(row.CheckOnly);
            var reserved = Work(row);
            row = row with { CheckOnly = true };
            return reserved;
        },
        [nameof(IHelpdeskIncidentDispatchService.FinishAsync)] = args =>
        {
            if (args[1] is true)
            {
                confirmed++;
                row = row with { CheckOnly = false, MessageId = null };
            }
            return Task.FromResult(Result.Success());
        },
    });

    private static Task<Result<HelpdeskIncidentDispatch?>> Work(HelpdeskIncidentDispatch? work) =>
        Task.FromResult(Result.Success(work));

    private IHelpdeskPlatformIncidentClient Platform() => InterfaceStub.Of<IHelpdeskPlatformIncidentClient>(new()
    {
        [nameof(IHelpdeskPlatformIncidentClient.FindAsync)] = args =>
        {
            Assert.Equal($"S-{Id:N}", args[0]);
            return Task.FromResult(visible ? new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "42")
                : new HelpdeskTicketResult(ambiguous ? HelpdeskTicketOutcome.Ambiguous : HelpdeskTicketOutcome.Missing));
        },
        [nameof(IHelpdeskPlatformIncidentClient.CreateAsync)] = args =>
        {
            Assert.True(created);
            creations.Add(JsonSerializer.Serialize(Assert.IsType<HelpdeskPlatformIncidentDraft>(args[0])));
            return Uncertain();
        },
        [nameof(IHelpdeskPlatformIncidentClient.ReadAsync)] = args =>
        {
            Check(args);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "42", "SOP-8", Start.AddDays(1),
                history.LastOrDefault()?.Status ?? HelpdeskRequestStatus.Received));
        },
        [nameof(IHelpdeskPlatformIncidentClient.ReadConversationAsync)] = args =>
        {
            Check(args);
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, receipts.ToArray(), history.ToArray(), true));
        },
        [nameof(IHelpdeskPlatformIncidentClient.ReopenAsync)] = args =>
        {
            Check(args);
            Assert.Contains(Assert.IsType<Guid>(args[2]), reopenReservations);
            transitions.Add(Assert.IsType<Guid>(args[2]));
            history.Add(new($"{transitions.Count}2", HelpdeskRequestStatus.InProgress, row.LastOccurredAtUtc));
            return Uncertain();
        },
        [nameof(IHelpdeskPlatformIncidentClient.CommentAsync)] = args =>
        {
            Check(args);
            Assert.True(row.CheckOnly);
            messages.Add(Assert.IsType<string>(args[3]));
            receipts.Add(new($"{messages.Count}3", null, row.LastOccurredAtUtc, row.LastOccurredAtUtc, (Guid)args[2]!));
            return Uncertain();
        },
    });

    private static void Check(object?[] args)
    {
        Assert.Equal($"S-{Id:N}", args[0]);
        Assert.Equal("42", args[1]);
    }

    private static Task<HelpdeskTicketResult> Uncertain() =>
        Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain));
}
