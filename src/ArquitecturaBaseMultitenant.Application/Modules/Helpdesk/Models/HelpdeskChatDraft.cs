using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Contenido del borrador guiado. Solo circula cifrado fuera de la operación autorizada.</summary>
internal sealed record HelpdeskChatDraft(Guid Id, Guid ChannelId, Guid ChatId, Guid? UserId, Guid? MethodId,
    DateTime? VerifiedAtUtc, DateTime ExpiresAtUtc, HelpdeskChatStep Step)
{
    public HelpdeskChatOrganization? Organization { get; init; }
    public int OrganizationNumber { get; init; }
    public int Page { get; init; }
    public HelpdeskRequestType? Type { get; init; }
    public string? Description { get; init; }
    public HelpdeskVisibility? Visibility { get; init; }
    public HelpdeskChatPhoto[] Photos { get; init; } = [];
    public HelpdeskChatChoice[] Choices { get; init; } = [];
    public override string ToString() => nameof(HelpdeskChatDraft);
}

internal enum HelpdeskChatStep
{
    Verify, None, Organization, Type, Description, Privacy, Photos, Review, Change, Confirmed, Expired, Revoked
}

internal sealed record HelpdeskChatChoice(string Token, string Action, HelpdeskChatOrganization? Organization = null, int Number = 0)
{
    internal static HelpdeskChatChoice Create(string action, HelpdeskChatOrganization? organization = null, int number = 0) =>
        new($"sr:{Guid.NewGuid():N}", action, organization, number);

    public override string ToString() => nameof(HelpdeskChatChoice);
}

internal sealed record HelpdeskChatPhoto(string MediaId, string MimeType, string? Sha256)
{
    public override string ToString() => nameof(HelpdeskChatPhoto);
}

internal sealed record HelpdeskChatOrganization(Guid TenantId, Guid PeriodId, string Name, string? Slug = null)
{
    public override string ToString() => nameof(HelpdeskChatOrganization);
}

internal sealed record HelpdeskChatAccount(Guid UserId, Guid MethodId, DateTime VerifiedAtUtc,
    IReadOnlyList<HelpdeskChatOrganization> Organizations, int MaxPhotos);

internal sealed record HelpdeskChatReply(string Text, IReadOnlyDictionary<string, string> Options)
{
    public override string ToString() => nameof(HelpdeskChatReply);
}

internal sealed record HelpdeskChatSubmission(Guid DraftId, Guid ChannelId, Guid ChatId, Guid MessageId,
    DateTime ExpiresAtUtc, Guid UserId, Guid MethodId, DateTime VerifiedAtUtc,
    HelpdeskChatOrganization Organization, CreateHelpdeskRequest Request, IReadOnlyList<HelpdeskChatPhoto> Photos)
{
    public HelpdeskRequestOrigin Origin { get; } = HelpdeskRequestOrigin.WhatsApp;
    public override string ToString() => nameof(HelpdeskChatSubmission);
}
