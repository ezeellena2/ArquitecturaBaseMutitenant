namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Identidad opaca con un dominio de hash por tema. No se puede usar para relacionar a una persona entre temas.</summary>
public abstract class ConversationTopicReporter : ITenantOwned
{
    public const int DigestLength = 64;

    protected ConversationTopicReporter() { }

    protected ConversationTopicReporter(Guid topicId, string digest)
    {
        TopicId = topicId;
        Digest = digest;
    }

    public Guid TenantId { get; private set; }
    public Guid TopicId { get; private set; }
    public string Digest { get; private set; } = null!;
}
