using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed class FormMissingTopicReporter : ConversationTopicReporter
{
    private FormMissingTopicReporter() { }

    public FormMissingTopicReporter(Guid topicId, string digest) : base(topicId, digest) { }
}
