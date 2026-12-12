using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Binding técnico previamente autorizado por el servidor. Nunca se admite desde HTTP.</summary>
public sealed record AssistantFinancialBinding(Guid? UserId, Access Access, Guid? ScopeTenantId,
    Guid? ChannelId = null, Guid? ChannelConversationId = null)
{
    public bool IsChannel => ChannelId is not null;

    public void Validate()
    {
        var validSubject = IsChannel
            ? UserId is null && ChannelId != Guid.Empty && ChannelConversationId is { } conversation && conversation != Guid.Empty
                && Access == Access.Business
            : UserId is { } user && user != Guid.Empty && ChannelConversationId is null;
        if (!validSubject || !Enum.IsDefined(Access)
            || (Access == Access.Platform ? ScopeTenantId is not null : ScopeTenantId is null || ScopeTenantId == Guid.Empty))
            throw new ArgumentException("A complete server binding is required.");
    }
}
