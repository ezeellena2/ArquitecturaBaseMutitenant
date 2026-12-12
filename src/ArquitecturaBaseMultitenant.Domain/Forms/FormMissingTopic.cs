using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed class FormMissingTopic : ConversationTopic
{
    private FormMissingTopic() { }

    public FormMissingTopic(string topic, string description, DateTime raisedAtUtc)
        : base(topic, description, raisedAtUtc) { }
}
