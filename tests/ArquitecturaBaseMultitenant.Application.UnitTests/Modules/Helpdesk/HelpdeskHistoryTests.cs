using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>H2 y X2. El corte completo conserva episodios. Un hueco jamás es prueba de borrado.</summary>
public sealed class HelpdeskHistoryTests
{
    private static readonly DateTime Start = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly List<HelpdeskFact> facts = [];
    private readonly List<HelpdeskMessage> messages = [];
    private readonly HelpdeskRequest request = HelpdeskRequest.Create(Guid.NewGuid(), Guid.NewGuid(), HelpdeskRequestOrigin.Web,
        HelpdeskRequestType.Problem, "Pantalla", "Sigue fallando", HelpdeskVisibility.Shared, Start).Value;

    [Fact]
    public async Task Close_reopen_and_late_reply_keep_distinct_facts_after_redelivery()
    {
        var writer = Writer();
        var first = new HelpdeskComment("11", "Antes", Start, Start, null);
        var last = new HelpdeskComment("12", "Después", Start.AddMinutes(4), Start.AddMinutes(4), null);
        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, [last, first],
            [new("41", HelpdeskRequestStatus.Resolved, Start.AddMinutes(1)),
             new("42", HelpdeskRequestStatus.InProgress, Start.AddMinutes(2))], true);
        Assert.True(await writer.ApplyAsync(request, page, Start.AddMinutes(5), Ct));
        Assert.False(await writer.ApplyAsync(request, page, Start.AddMinutes(6), Ct));
        Assert.Equal(["comment:11", "status:41", "status:42", "comment:12"], facts.Select(f => f.SourceId));
        Assert.Equal(facts[0].Episode, facts[1].Episode);
        Assert.NotEqual(facts[1].Episode, facts[2].Episode);
        Assert.Equal(facts[2].Episode, facts[3].Episode);
        Assert.Null(request.Resolution);
        Assert.Equal(2, messages.Count);
    }

    [Fact]
    public async Task Partial_read_removes_only_explicit_withdrawals_and_does_not_add_an_internal_note()
    {
        var writer = Writer();
        var first = new HelpdeskComment("1", "Público", Start, Start, null);
        var second = first with { Id = "2" };
        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, [first, second], [], true);
        Assert.True(await writer.ApplyAsync(request, page, Start, Ct));
        var now = Start.AddHours(1);
        var withdrawn = first with { Text = null, UpdatedAtUtc = now };
        var gap = new HelpdeskConversationResult(HelpdeskTicketOutcome.Unavailable,
            [withdrawn, first with { Id = "3" }], [], false);
        Assert.True(await writer.ApplyAsync(request, gap, now, Ct));
        Assert.Null(messages[0].Text);
        Assert.NotNull(facts[0].WithdrawnAtUtc);
        Assert.Equal("Público", messages[1].Text);
        Assert.Equal(2, request.ConversationRevision);
        var edit = second with { Text = "Editado", UpdatedAtUtc = now };
        Assert.True(await writer.ApplyAsync(request, page with
        {
            Comments = [withdrawn, edit, first with { Id = "4", MessageId = Guid.NewGuid() }]
        }, now, Ct));
        Assert.Equal("Editado", messages[1].Text);
        Assert.Equal(2, request.ConversationRevision);
        Assert.Equal(2, messages.Count);
    }

    [Fact]
    public async Task A_single_refresh_with_reopening_and_new_resolution_restarts_only_the_resolution_deadline()
    {
        var writer = Writer();
        var first = Start.AddHours(1);
        var latest = first.AddDays(8);
        var commentTime = latest.AddHours(3);
        var initial = new HelpdeskStatusChange("11", HelpdeskRequestStatus.Resolved, first);
        Assert.True(request.LinkTicket("456", "SOP-9", Start));
        Assert.True(await writer.ApplyAsync(request, new(HelpdeskTicketOutcome.Linked, [], [initial], true), first, Ct));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, first));
        var old = request.Resolution!.Value;

        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked, [],
            [initial, new("12", HelpdeskRequestStatus.InProgress, latest.AddMinutes(-1)),
             new("13", HelpdeskRequestStatus.Resolved, latest)], true);
        Assert.True(request.RequestRefresh(latest));
        Assert.True(await writer.ApplyAsync(request, page, latest, Ct));
        request.ApplyStatus(HelpdeskRequestStatus.Resolved, latest);
        var current = request.Resolution!.Value;
        Assert.NotEqual(old, current);
        Assert.Equal(latest, request.ClosedAtUtc);
        Assert.Equal(latest, request.StatusChangedAtUtc);
        Assert.False(await writer.ApplyAsync(request, page, latest, Ct));
        Assert.Equal(3, facts.Count);
        Assert.True(request.RequestRefresh(commentTime));
        var comment = new HelpdeskComment("14", "Gracias", commentTime, commentTime, null);
        Assert.True(await writer.ApplyAsync(request, page with { Comments = [comment] }, commentTime, Ct));
        request.ApplyStatus(HelpdeskRequestStatus.Resolved, commentTime);
        Assert.Equal(current, request.Resolution);
        Assert.Equal(latest, request.ClosedAtUtc);
        Assert.Equal(latest, request.StatusChangedAtUtc);
        Assert.Equal(4, facts.Count);
        var author = request.AuthorId!.Value;
        var period = request.AuthorPeriodId!.Value;
        Assert.False(request.CanConfirm(author, period, old, commentTime, 7));
        Assert.True(request.CanConfirm(author, period, current, latest.AddDays(7).AddSeconds(-1), 7));
        Assert.False(request.CanConfirm(author, period, current, latest.AddDays(7), 7));
        var limits = new HelpdeskSettingsResponse(10, 5, 5, 30, 180, 1);
        Assert.False(HelpdeskRetentionWindow.From(limits, first.AddDays(30), true).Expired(request));
        Assert.True(HelpdeskRetentionWindow.From(limits, latest.AddDays(30), true).Expired(request));
    }

    [Fact]
    public async Task A_comment_in_the_first_refresh_does_not_move_the_resolution_time()
    {
        var closed = Start.AddDays(1);
        var replied = closed.AddHours(3);
        Assert.True(request.LinkTicket("456", "SOP-9", Start));
        var page = new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
            [new("22", "Después de cerrar", replied, replied, null)],
            [new("21", HelpdeskRequestStatus.Resolved, closed)], true);
        Assert.True(await Writer().ApplyAsync(request, page, replied, Ct));
        request.ApplyStatus(HelpdeskRequestStatus.Resolved, replied);
        Assert.Equal(closed, request.ClosedAtUtc);
        Assert.Equal(closed, request.StatusChangedAtUtc);
        Assert.Equal(replied, request.JiraUpdatedAtUtc);
        Assert.Equal(replied, request.LastChangedAtUtc);
    }

    private HelpdeskHistoryWriter Writer() => new(InterfaceStub.Of<IHelpdeskMessageRepository>(new()
    {
        [nameof(IHelpdeskMessageRepository.PublishedAsync)] = _ =>
            Task.FromResult<IReadOnlyList<(HelpdeskFact, HelpdeskMessage)>>(
                messages.Select(m => (facts.Single(f => f.Revision == m.FactRevision), m)).ToArray()),
        [nameof(IHelpdeskMessageRepository.KnownAsync)] = args =>
            Task.FromResult(facts.Select(f => f.SourceId).Intersect((string[])args[1]!).ToArray()),
        [nameof(IHelpdeskMessageRepository.AddFact)] = args =>
        {
            facts.Add((HelpdeskFact)args[0]!);
            return null;
        },
        [nameof(IHelpdeskMessageRepository.Add)] = args =>
        {
            messages.Add((HelpdeskMessage)args[0]!);
            return null;
        },
    }));
}
