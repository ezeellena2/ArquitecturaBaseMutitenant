using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public sealed class WhatsAppUnansweredTopicReporter : ConversationTopicReporter
{
    private WhatsAppUnansweredTopicReporter() { }

    public WhatsAppUnansweredTopicReporter(Guid topicId, string digest) : base(topicId, digest) { }
}
