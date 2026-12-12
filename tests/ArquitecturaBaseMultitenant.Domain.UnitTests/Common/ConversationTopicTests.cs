using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Common;

public sealed class ConversationTopicTests
{
    private static readonly DateTime First = new(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Reviewer = Guid.Parse("f9fa77cf-2a98-4a41-98f8-3acfda686af1");

    [Fact]
    public void A_new_topic_requires_review_and_counts_each_person_at_most_once()
    {
        var topic = new FormMissingTopic("Revisión  del vehículo", "Piden un formulario de control.", First);

        topic.RecordQuestion(addsPerson: true, First);
        topic.RecordQuestion(addsPerson: false, First.AddMinutes(1));

        Assert.Equal("revision del vehiculo", topic.TopicKey);
        Assert.Equal(2, topic.Questions);
        Assert.Equal(1, topic.People);
        Assert.Equal(ConversationTopicState.Unreviewed, topic.State);
        Assert.True(topic.Review(Reviewer, First.AddMinutes(2)).IsSuccess);
        Assert.Equal(ConversationTopicState.Open, topic.State);
        Assert.Equal(Reviewer, topic.ReviewedByUserId);
    }

    [Fact]
    public void A_late_previous_question_does_not_reopen_the_topic_but_a_new_one_does()
    {
        var topic = new FormMissingTopic("Control", "Piden un formulario de control.", First);
        topic.RecordQuestion(addsPerson: true, First);
        Assert.True(topic.Review(Reviewer, First.AddMinutes(1)).IsSuccess);
        Assert.True(topic.Dismiss(Reviewer, First.AddMinutes(3)).IsSuccess);

        topic.RecordQuestion(addsPerson: false, First.AddMinutes(2));
        Assert.Equal(ConversationTopicState.Dismissed, topic.State);
        Assert.False(topic.Review(Reviewer, First.AddMinutes(3)).IsSuccess);

        topic.RecordQuestion(addsPerson: true, First.AddMinutes(4));
        Assert.Equal(ConversationTopicState.Unreviewed, topic.State);
        Assert.Null(topic.ReviewedByUserId);
        Assert.Null(topic.DismissedByUserId);
        Assert.Equal(3, topic.Questions);
        Assert.Equal(2, topic.People);
        Assert.Equal(First.AddMinutes(4), topic.LastAtUtc);
    }
}
