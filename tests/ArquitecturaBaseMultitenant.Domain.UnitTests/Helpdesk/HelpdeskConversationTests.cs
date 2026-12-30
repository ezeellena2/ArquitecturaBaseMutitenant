using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>Los avisos se ordenan por pedido y el período no puede retroceder su lectura.</summary>
public sealed class HelpdeskConversationTests
{
    private static readonly DateTime Start = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private readonly HelpdeskRequest request = HelpdeskRequest.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
        HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Pago", "Falla al guardar", HelpdeskVisibility.Private, Start).Value;

    [Fact]
    public void A_late_receipt_does_not_move_the_participant_back_or_change_the_queue()
    {
        var participant = HelpdeskParticipant.ForAuthor(request);
        var queueRevision = request.Revision;
        var first = request.RecordFact(HelpdeskFactKind.Reply, "comment:25", Start);
        var second = request.RecordFact(HelpdeskFactKind.Resolution, "status:12", Start.AddMinutes(2));
        Assert.Equal(first.Episode, second.Episode);
        Assert.Equal(2, second.Revision);
        Assert.True(participant.MarkSeen(second.Revision));
        Assert.False(participant.MarkSeen(first.Revision));
        Assert.False(participant.MarkSeen(0));
        Assert.Equal(2, participant.SeenRevision);
        Assert.Equal(queueRevision, request.Revision);
    }

    [Fact]
    public void Reopening_starts_a_new_episode_and_invalidates_the_previous_resolution()
    {
        var first = request.RecordFact(HelpdeskFactKind.Resolution, "status:1", Start);
        var reopened = request.RecordFact(HelpdeskFactKind.Reopening, "status:2", Start.AddHours(1));
        Assert.Null(request.Resolution);
        Assert.NotEqual(first.Episode, reopened.Episode);
        var second = request.RecordFact(HelpdeskFactKind.Resolution, "status:3", Start.AddHours(2));
        Assert.Equal(second.Episode, reopened.Episode);
        Assert.Equal(second.Id, request.Resolution);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(3, request.ConversationRevision);
    }

    [Fact]
    public void Withdrawal_is_idempotent_and_does_not_create_a_new_notice()
    {
        var fact = request.RecordFact(HelpdeskFactKind.Reply, "comment:1", Start);
        Assert.True(fact.Withdraw(Start.AddMinutes(1)));
        Assert.False(fact.Withdraw(Start.AddMinutes(2)));
        Assert.Equal(Start.AddMinutes(1), fact.WithdrawnAtUtc);
        Assert.Equal(1, request.ConversationRevision);
    }
}
