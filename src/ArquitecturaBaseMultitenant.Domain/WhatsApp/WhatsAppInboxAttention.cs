using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public enum WhatsAppAttentionMode { Person, Assistant }

public enum WhatsAppAttentionReturnRule { Idle, Resolved, Never }

public enum WhatsAppNeedsPersonReason { AssistantFailed, DailyReplyLimit, DailyOfferLimit, MonthlyLimit, RequestedPerson, AudioTranscriptionFailed }

/// <summary>La política de atención de una bandeja de la organización.</summary>
public sealed class WhatsAppInboxAttention : Entity, ITenantOwned, IAuditable, IVersioned
{
    public const int MinimumIdleMinutes = 5;
    public const int MaximumIdleMinutes = 1440;
    public const int DefaultIdleMinutes = 30;

    private WhatsAppInboxAttention() { }

    public Guid TenantId { get; private set; }
    public WhatsAppInbox Inbox { get; private set; }
    public WhatsAppAttentionMode Mode { get; private set; } = WhatsAppAttentionMode.Person;
    public WhatsAppAttentionReturnRule ReturnRule { get; private set; } = WhatsAppAttentionReturnRule.Never;
    public int? IdleMinutes { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static WhatsAppInboxAttention Create(WhatsAppInbox inbox)
    {
        if (!Enum.IsDefined(inbox)) throw new ArgumentOutOfRangeException(nameof(inbox));
        return new WhatsAppInboxAttention { Inbox = inbox };
    }

    public static Result Validate(WhatsAppAttentionMode mode, WhatsAppAttentionReturnRule rule, int? idleMinutes)
    {
        if (!Enum.IsDefined(mode) || !Enum.IsDefined(rule)) return Result.Failure(WhatsAppAttentionErrors.Invalid);
        if (rule == WhatsAppAttentionReturnRule.Idle && idleMinutes is { } minutes
            && minutes is not (>= MinimumIdleMinutes and <= MaximumIdleMinutes))
            return Result.Failure(WhatsAppAttentionErrors.Invalid);
        if (rule != WhatsAppAttentionReturnRule.Idle && idleMinutes is not null)
            return Result.Failure(WhatsAppAttentionErrors.Invalid);
        return Result.Success();
    }

    public Result Configure(WhatsAppAttentionMode mode, WhatsAppAttentionReturnRule rule, int? idleMinutes)
    {
        var valid = Validate(mode, rule, idleMinutes);
        if (valid.IsFailure) return valid;
        Mode = mode;
        ReturnRule = rule;
        IdleMinutes = rule == WhatsAppAttentionReturnRule.Idle ? idleMinutes ?? DefaultIdleMinutes : null;
        return Result.Success();
    }

    internal bool IsReturnDue(DateTime lastMessageAtUtc, DateTime? resolvedAtUtc, DateTime receivedAtUtc) => ReturnRule switch
    {
        WhatsAppAttentionReturnRule.Idle => IdleMinutes is { } idleMinutes
            && receivedAtUtc >= lastMessageAtUtc.AddMinutes(idleMinutes),
        WhatsAppAttentionReturnRule.Resolved => resolvedAtUtc is { } resolved && receivedAtUtc >= resolved,
        _ => false,
    };
}
