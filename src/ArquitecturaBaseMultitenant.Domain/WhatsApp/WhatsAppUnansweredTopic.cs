using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public sealed class WhatsAppUnansweredTopic : ConversationTopic
{
    private WhatsAppUnansweredTopic() { }

    public WhatsAppUnansweredTopic(string topic, string description, DateTime raisedAtUtc)
        : base(topic, description, raisedAtUtc) { }
}
