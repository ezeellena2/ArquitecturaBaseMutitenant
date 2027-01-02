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
    public const int CurrentEngineVersion = PersonChannelEngineVersion;
    // Una copia previa lo correría como una pregunta del Inicio, con lecturas excluidas de WhatsApp y sin volver a mirar el permiso del chat.
    public const int PersonChannelEngineVersion = 8;
    // Una copia previa no sabe reconstruir la consulta elegida y podría tomar la etiqueta por texto libre.
    public const int CompanyChoiceEngineVersion = 7;
    public const int ContextEngineVersion = 6;
    public const int HomeAuthoringHandoffEngineVersion = 5;
    public const int HomeMediaEngineVersion = 4;
    public const int ChannelEngineVersion = 3;
    public const int ChannelAuthoringEngineVersion = 4;
    public const int WithActionsEngineVersion = 2;
    /// <summary>La versión de un turno sin acciones: la sigue tomando la copia anterior (0060).</summary>
    public const int WithoutActionsEngineVersion = 1;
    public int EngineVersion { get; private set; }
    /// <summary>El canal por el que preguntó la persona dueña del turno; null en la app. Limita qué puede leer cada herramienta.</summary>
    public AssistantTurnChannel? Channel { get; private set; }
    public AssistantHomeAuthoringKind? AuthoringHandoffKind { get; private set; }
    public Guid? AuthoringHandoffProposalId { get; private set; }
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
        string effort, AssistantKeyFunding funding, DateTime nowUtc, DateTime deadlineAtUtc, bool offersActions = false, bool includesAudio = false,
        bool offersAuthoring = false, bool offersAuthoringHandoff = false, bool hasContext = false, bool hasCompanyChoice = false,
        AssistantTurnChannel? channel = null)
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
        if (offersAuthoringHandoff && (access != Access.Business || offersAuthoring))
            throw new ArgumentException("Only an ordinary business turn can offer an authoring handoff.");
        if (channel is { } source && (!Enum.IsDefined(source) || access != Access.Business || offersActions || offersAuthoring || offersAuthoringHandoff))
            throw new ArgumentException("A channel question is an ordinary business turn without actions or authoring.");
        return new(turnId)
        {
            OwnerUserId = owner,
            Access = access,
            ScopeTenantId = tenantId,
            TenantKind = kind,
            Culture = culture,
            TimeZoneId = timeZoneId,
            SessionStartedAtUtc = sessionStartedAtUtc,
            Channel = channel,
            ModelId = modelId,
            ProviderModelId = providerModelId,
            Effort = effort,
            Funding = funding,
            EngineVersion = channel is not null ? PersonChannelEngineVersion : EngineFor(offersActions, includesAudio || offersAuthoring,
                offersAuthoringHandoff, hasContext, hasCompanyChoice),
            CreatedAtUtc = nowUtc,
            DeadlineAtUtc = deadlineAtUtc,
        };
    }

    private static int EngineFor(bool offersActions, bool usesHomeMedia, bool offersAuthoringHandoff, bool hasContext, bool hasCompanyChoice) =>
        hasCompanyChoice ? CompanyChoiceEngineVersion
        : hasContext ? ContextEngineVersion
        : offersAuthoringHandoff ? HomeAuthoringHandoffEngineVersion
        : usesHomeMedia ? HomeMediaEngineVersion
        : offersActions ? WithActionsEngineVersion : WithoutActionsEngineVersion;

    public static AssistantTurnWork CreateChannel(Guid turnId, AssistantFinancialBinding channel,
        string culture, string timeZoneId, Guid modelId, string providerModelId, string effort, AssistantKeyFunding funding,
        DateTime nowUtc, DateTime deadlineAtUtc, bool offersAuthoring = false)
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
            EngineVersion = offersAuthoring ? ChannelAuthoringEngineVersion : ChannelEngineVersion,
            CreatedAtUtc = nowUtc,
            DeadlineAtUtc = deadlineAtUtc,
        };
    }

    public bool IsTerminal => Status is AssistantTurnStatus.Complete or AssistantTurnStatus.Stopped or AssistantTurnStatus.Failed;
    public bool OffersChannelAuthoring() => ChannelId is not null && EngineVersion == ChannelAuthoringEngineVersion;

    /// <summary>El primer modelo ya cerró su llamada y la otra invocación todavía no empezó. El servicio guarda también la reserva.</summary>
    public bool TrySealAuthoringHandoff(AssistantHomeAuthoringHandoff handoff, Guid lease, int sequence, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        if (!Enum.IsDefined(handoff.Kind) || handoff.ModelId == Guid.Empty || handoff.PreviousProposalId == Guid.Empty
            || (handoff.Kind == AssistantHomeAuthoringKind.Continue) != handoff.PreviousProposalId.HasValue || nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The authoring handoff must bind an exact model and, when continuing, an exact proposal.");
        ArgumentException.ThrowIfNullOrWhiteSpace(handoff.ProviderModelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(handoff.Effort);
        if (EngineVersion < HomeAuthoringHandoffEngineVersion || AuthoringHandoffKind is not null
            || Status != AssistantTurnStatus.Running || StopRequested || nowUtc >= DeadlineAtUtc
            || LeaseId != lease || LeaseExpiresAtUtc is not { } expiresAtUtc || nowUtc >= expiresAtUtc
            || CallStarted || sequence <= 0 || CallSequence != sequence)
            return false;
        AuthoringHandoffKind = handoff.Kind;
        AuthoringHandoffProposalId = handoff.PreviousProposalId;
        ModelId = handoff.ModelId;
        ProviderModelId = handoff.ProviderModelId;
        Effort = handoff.Effort;
        return true;
    }

    /// <summary>
    /// KAN-708: desde cuándo espera un lugar sin que nadie lo vaya a despertar; null si no espera o si ya lo despertaron. El
    /// tiempo de espera no cuenta para su plazo: al despertarlo o al tomarlo se le suma al plazo.
    /// </summary>
    public DateTime? QueuedAtUtc { get; private set; }

    /// <summary>La consulta no tiene lugar todavía: queda pendiente y en espera, sin lease.</summary>
    public void Wait(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC instant is required.", nameof(nowUtc));
        if (IsTerminal) return;
        // La que estaba en curso en una copia caída vuelve a pendiente: espera su lugar como las demás y la despierta otra.
        if (Status == AssistantTurnStatus.Running && LeaseExpiresAtUtc <= nowUtc)
        {
            Status = AssistantTurnStatus.Pending; LeaseId = null; LeaseExpiresAtUtc = null;
        }
        QueuedAtUtc ??= nowUtc;
    }

    /// <summary>Se liberó un lugar: deja de esperar, con el plazo corrido lo que esperó, y quien la despierta la encola.</summary>
    public void Wake(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC instant is required.", nameof(nowUtc));
        if (QueuedAtUtc is not { } queuedAtUtc) return;
        if (nowUtc > queuedAtUtc) DeadlineAtUtc = DeadlineAtUtc.Add(nowUtc - queuedAtUtc);
        QueuedAtUtc = null;
    }

    public bool Claim(Guid lease, DateTime nowUtc, TimeSpan leaseDuration)
    {
        if (lease == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC lease is required.");
        if (IsTerminal || (LeaseExpiresAtUtc > nowUtc && LeaseId != lease)) return false;
        Wake(nowUtc);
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
        Status = Enum.Parse<AssistantTurnStatus>(status); LeaseExpiresAtUtc = null; LeaseId = null; QueuedAtUtc = null;
    }
}
