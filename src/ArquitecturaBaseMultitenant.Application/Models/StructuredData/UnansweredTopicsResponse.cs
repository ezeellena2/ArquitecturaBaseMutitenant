namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public enum UnansweredTopicState { Unreviewed, Open, Dismissed }

public sealed record UnansweredTopicResponse(Guid Id, string Topic, string Description, int Questions, int People, DateTime LastAtUtc,
    UnansweredTopicState State, string? ReviewedBy, DateTime? ReviewedAtUtc, string? DismissedBy, DateTime? DismissedAtUtc, uint Version)
{
    public override string ToString() => nameof(UnansweredTopicResponse);
}

public sealed record UnansweredTopicCountResponse(int Topics, int Questions);

public sealed record UnansweredTopicFilterCountsResponse(UnansweredTopicCountResponse Pending, UnansweredTopicCountResponse Unreviewed,
    UnansweredTopicCountResponse Open, UnansweredTopicCountResponse Dismissed);
