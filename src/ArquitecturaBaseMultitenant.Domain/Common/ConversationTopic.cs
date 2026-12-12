using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

public enum ConversationTopicState { Unreviewed, Open, Dismissed }

/// <summary>Un tema agregado. No conserva quién preguntó ni el mensaje que originó el tema.</summary>
public abstract class ConversationTopic : Entity, ITenantOwned, IVersioned
{
    protected ConversationTopic() { }

    protected ConversationTopic(string topic, string description, DateTime raisedAtUtc)
    {
        Topic = topic.Trim();
        TopicKey = KeyFor(Topic);
        Description = description.Trim();
        LastAtUtc = raisedAtUtc;
    }

    public Guid TenantId { get; private set; }
    public string Topic { get; private set; } = null!;
    public string TopicKey { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public int Questions { get; private set; }
    public int People { get; private set; }
    public DateTime LastAtUtc { get; private set; }
    public ConversationTopicState State { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public Guid? DismissedByUserId { get; private set; }
    public string? DismissedBySort { get; private set; }
    public DateTime? DismissedAtUtc { get; private set; }
    public uint Version { get; private set; }

    public static string KeyFor(string topic) => IdentifierNormalizer.FoldDiacritics(topic, collapseWhitespace: true);

    public void RecordQuestion(bool addsPerson, DateTime askedAtUtc)
    {
        Questions++;
        if (addsPerson) People++;
        if (askedAtUtc <= LastAtUtc) return;
        LastAtUtc = askedAtUtc;

        if (State != ConversationTopicState.Dismissed || askedAtUtc <= DismissedAtUtc) return;
        State = ConversationTopicState.Unreviewed;
        DismissedByUserId = null;
        DismissedBySort = null;
        DismissedAtUtc = null;
        ReviewedByUserId = null;
        ReviewedAtUtc = null;
    }

    public Result Review(Guid reviewerId, DateTime nowUtc)
    {
        if (State != ConversationTopicState.Unreviewed) return RequestErrors.ConcurrencyConflict;
        State = ConversationTopicState.Open;
        ReviewedByUserId = reviewerId;
        ReviewedAtUtc = nowUtc;
        return Result.Success();
    }

    public Result Dismiss(Guid reviewerId, DateTime nowUtc, string? displayName = null)
    {
        if (State == ConversationTopicState.Dismissed) return RequestErrors.ConcurrencyConflict;
        State = ConversationTopicState.Dismissed;
        DismissedByUserId = reviewerId;
        DismissedBySort = string.IsNullOrWhiteSpace(displayName) ? null : IdentifierNormalizer.NormalizeKey(displayName);
        DismissedAtUtc = nowUtc;
        return Result.Success();
    }
}
