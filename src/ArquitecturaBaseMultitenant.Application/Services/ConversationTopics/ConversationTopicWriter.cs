using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;

internal sealed class ConversationTopicWriter<TTopic>(IConversationTopicRepository<TTopic> topics) where TTopic : ConversationTopic
{
    internal async Task RecordAsync(StructuredMissingForm report, Func<string, string, DateTime, TTopic> create, CancellationToken ct)
    {
        if (report.ReporterId is not { } reporter || reporter == Guid.Empty || report.AskedAtUtc is not { } askedAtUtc ||
            string.IsNullOrWhiteSpace(report.Topic) || report.Topic.Length > TextLimits.OrganizationName ||
            string.IsNullOrWhiteSpace(report.Description) || report.Description.Length > TextLimits.Description) return;

        var key = ConversationTopic.KeyFor(report.Topic);
        if (key.Length == 0) return;
        var topic = await topics.LockForQuestionAsync(key, ct);
        if (topic is null)
        {
            topic = create(report.Topic, report.Description, askedAtUtc);
            topics.Add(topic);
        }
        var addsPerson = await topics.TryAddReporterAsync(topic.Id, reporter, ct);
        topic.RecordQuestion(addsPerson, askedAtUtc);
    }
}
