using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Technical discovery binding. No prompt, response, arguments, filenames or credentials.</summary>
public sealed class AssistantTurnWork : Entity
{
    private AssistantTurnWork() { }
    private AssistantTurnWork(Guid id) : base(id) { }
    public Guid? OwnerUserId { get; private set; }
    public Guid? ChannelId { get; private set; }
    public Guid? ChannelConversationId { get; private set; }
    public Access Access { get; private set; }
    public Guid? ScopeTenantId { get; private set; }
    public TenantKind? TenantKind { get; private set; }
    public DateTime? SessionStartedAtUtc { get; private set; }
    public string Culture { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = string.Empty;
    public AssistantTurnStatus Status { get; private set; } = AssistantTurnStatus.Pending;
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime DeadlineAtUtc { get; private set; }
    public bool StopRequested { get; private set; }
    public bool CallStarted { get; private set; }
    public int CallSequence { get; private set; }
    public Guid ModelId { get; private set; }
    public string ProviderModelId { get; private set; } = string.Empty;
    public string Effort { get; private set; } = string.Empty;
    public AssistantKeyFunding Funding { get; private set; }
    /// <summary>
    /// La versión del motor que selló el turno (0064 §6). Una copia toma solo los que conoce; los de una versión más nueva
    /// esperan a la copia que los conoce y, si nadie los toma antes de su plazo, vencen y devuelven el cupo. La 2 es la de un
    /// turno que ofrece acciones (0068 §6): una copia anterior no sabe ofrecerlas, así que no lo toma.
    /// </summary>
    public const int CurrentEngineVersion = 3;
    public const int WithActionsEngineVersion = 2;
    /// <summary>La versión de un turno sin acciones: la sigue tomando la copia anterior (0060).</summary>
    public const int WithoutActionsEngineVersion = 1;
    public int EngineVersion { get; private set; }
    /// <summary>0064 §11: un <c>traceparent</c> W3C, la única forma que entra.</summary>
    public const int TraceParentLength = 55;
    /// <summary>
    /// 0064 §11: el contexto de traza de quien pidió el turno, que el worker continúa con una actividad por turno; nulo sin traza
    /// o en los turnos de antes.
    /// </summary>
    public string? TraceParent { get; private set; }
    /// <summary>Se guarda una sola vez, al aceptar el turno.</summary>
    public void RecordTrace(string traceParent)
    {
        if (traceParent is not { Length: TraceParentLength })
            throw new ArgumentException("A trace context is a W3C traceparent.", nameof(traceParent));
        TraceParent ??= traceParent;
    }
    public static AssistantTurnWork Create(Guid turnId, Guid owner, Access access, Guid? tenantId, TenantKind? kind,
        string culture, string timeZoneId, DateTime? sessionStartedAtUtc, Guid modelId, string providerModelId,
        string effort, AssistantKeyFunding funding, DateTime nowUtc, DateTime deadlineAtUtc, bool offersActions = false)
    {
        new AssistantFinancialBinding(owner, access, tenantId).Validate();
        if (turnId == Guid.Empty || modelId == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc ||
            deadlineAtUtc.Kind != DateTimeKind.Utc || deadlineAtUtc <= nowUtc ||
            sessionStartedAtUtc is { Kind: not DateTimeKind.Utc } || !Enum.IsDefined(funding) ||
            (access == Access.Platform ? kind is not null : kind != (access == Access.Consumer ? Domain.Tenancy.TenantKind.Personal : Domain.Tenancy.TenantKind.Business)))
            throw new ArgumentException("A complete server work binding is required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerModelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(effort);
        return new(turnId)
        {
            OwnerUserId = owner,
            Access = access,
            ScopeTenantId = tenantId,
            TenantKind = kind,
            Culture = culture,
            TimeZoneId = timeZoneId,
            SessionStartedAtUtc = sessionStartedAtUtc,
            ModelId = modelId,
            ProviderModelId = providerModelId,
            Effort = effort,
            Funding = funding,
            EngineVersion = offersActions ? WithActionsEngineVersion : WithoutActionsEngineVersion,
            CreatedAtUtc = nowUtc,
            DeadlineAtUtc = deadlineAtUtc,
        };
    }
    public static AssistantTurnWork CreateChannel(Guid turnId, AssistantFinancialBinding channel,
        string culture, string timeZoneId, Guid modelId, string providerModelId, string effort, AssistantKeyFunding funding,
        DateTime nowUtc, DateTime deadlineAtUtc)
    {
        channel.Validate();
        if (!channel.IsChannel || turnId == Guid.Empty || modelId == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc
            || deadlineAtUtc.Kind != DateTimeKind.Utc || deadlineAtUtc <= nowUtc || !Enum.IsDefined(funding))
            throw new ArgumentException("A complete channel work binding is required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerModelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(effort);
        return new(turnId)
        {
            Access = Access.Business,
            TenantKind = Domain.Tenancy.TenantKind.Business,
            ScopeTenantId = channel.ScopeTenantId,
            ChannelId = channel.ChannelId,
            ChannelConversationId = channel.ChannelConversationId,
            Culture = culture,
            TimeZoneId = timeZoneId,
            ModelId = modelId,
            ProviderModelId = providerModelId,
            Effort = effort,
            Funding = funding,
            EngineVersion = CurrentEngineVersion,
            CreatedAtUtc = nowUtc,
            DeadlineAtUtc = deadlineAtUtc,
        };
    }

    public bool IsTerminal => Status is AssistantTurnStatus.Complete or AssistantTurnStatus.Stopped or AssistantTurnStatus.Failed;
    public bool Claim(Guid lease, DateTime nowUtc, TimeSpan leaseDuration)
    {
        if (lease == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC lease is required.");
        if (IsTerminal || (LeaseExpiresAtUtc > nowUtc && LeaseId != lease)) return false;
        LeaseId = lease; LeaseExpiresAtUtc = nowUtc.Add(leaseDuration); Status = AssistantTurnStatus.Running;
        return true;
    }
    public void Renew(DateTime nowUtc, TimeSpan leaseDuration) => LeaseExpiresAtUtc = nowUtc.Add(leaseDuration);
    public void BeginCall(int sequence)
    {
        if (CallStarted || sequence != CallSequence + 1) throw new InvalidOperationException("A provider call cannot be redelivered.");
        CallStarted = true; CallSequence = sequence;
    }
    public void EndCall() => CallStarted = false;
    public void RequestStop() => StopRequested = true;
    public void Finish(string status)
    {
        if (status is not ("Complete" or "Stopped" or "Failed")) throw new ArgumentException("A terminal status is required.", nameof(status));
        Status = Enum.Parse<AssistantTurnStatus>(status); LeaseExpiresAtUtc = null; LeaseId = null;
    }
}
