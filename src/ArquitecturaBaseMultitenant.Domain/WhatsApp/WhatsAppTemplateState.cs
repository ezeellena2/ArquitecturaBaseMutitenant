using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Lo que Meta dice de una plantilla (nombre e idioma) en una cuenta de WhatsApp: estado, categoría y motivo del rechazo.
/// Es global, como los números: lo escriben el webhook y la sincronización sin entrar a una organización, y cada una lee
/// solo el de las cuentas de sus números. El motivo es el código de Meta (INVALID_FORMAT); nunca un texto libre.
/// </summary>
public sealed class WhatsAppTemplateState : Entity
{
    /// <summary>Se desconectó el último número de la cuenta: la única revisión que se resuelve sola, cuando su organización la reconecta.</summary>
    public const string AccountDisconnected = "account_disconnected";

    private WhatsAppTemplateState() { }

    public string WabaId { get; private set; } = string.Empty;
    public string MetaName { get; private set; } = string.Empty;
    public string MetaLanguage { get; private set; } = string.Empty;
    public string? MetaTemplateId { get; private set; }
    public WhatsAppTemplateStatus Status { get; private set; }
    public WhatsAppTemplateCategory Category { get; private set; }
    public WhatsAppTemplateHeaderFormat? HeaderFormat { get; private set; }
    public string? RejectionReason { get; private set; }
    public bool IsUnowned { get; private set; }
    // La plantilla local es inmutable. Cada recreación tiene un Id nuevo.
    public Guid? SourceTemplateId { get; private set; }
    public long? SourceVersion { get; private set; }
    public DateTime? RemovalRequestedAtUtc { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public Guid? SourceOrganizationId { get; private set; }
    public Guid? SourceChannelId { get; private set; }
    public Guid? OperationId { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public string? ReviewReason { get; private set; }
    public bool PendingDeletion { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    /// <summary>
    /// La hora de Meta del último estado aplicado (la de la entrada del webhook, o la de la lista entera de la sincronización):
    /// Meta no garantiza el orden y uno más viejo no pisa lo guardado (KAN-676). Null hasta el primero que la trae.
    /// </summary>
    public DateTime? StatusEventAtUtc { get; private set; }
    /// <summary>
    /// La hora de Meta de la última categoría aplicada. Va aparte de la del estado: <c>template_category_update</c> y
    /// <c>message_template_status_update</c> llegan por separado, y una categoría nueva no vuelve viejo un estado (KAN-676).
    /// </summary>
    public DateTime? CategoryEventAtUtc { get; private set; }

    public static WhatsAppTemplateState Create(string wabaId, string metaName, string metaLanguage, WhatsAppTemplateCategory category, DateTime nowUtc) =>
        NewState(wabaId, metaName, metaLanguage, category, nowUtc, isUnowned: true, pendingDeletion: false);

    public static WhatsAppTemplateState CreateIssued(string wabaId, string metaName, string metaLanguage, WhatsAppTemplateCategory category, DateTime nowUtc) =>
        NewState(wabaId, metaName, metaLanguage, category, nowUtc, isUnowned: false, pendingDeletion: false);

    public static WhatsAppTemplateState CreatePendingDeletion(string wabaId, string metaName, string metaLanguage, WhatsAppTemplateCategory category, DateTime nowUtc) =>
        NewState(wabaId, metaName, metaLanguage, category, nowUtc, isUnowned: true, pendingDeletion: true);

    private static WhatsAppTemplateState NewState(string wabaId, string metaName, string metaLanguage, WhatsAppTemplateCategory category,
        DateTime nowUtc, bool isUnowned, bool pendingDeletion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(metaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(metaLanguage);
        return new WhatsAppTemplateState
        {
            WabaId = wabaId,
            MetaName = metaName,
            MetaLanguage = WhatsAppTemplateBase.ToMetaLanguage(metaLanguage),
            Category = category,
            Status = WhatsAppTemplateStatus.Pending,
            IsUnowned = isUnowned,
            PendingDeletion = pendingDeletion,
            UpdatedAtUtc = nowUtc,
        };
    }

    public void RequestCreation(Guid templateId, Guid? organizationId, Guid channelId)
    {
        SourceTemplateId = templateId;
        SourceOrganizationId = organizationId;
        SourceChannelId = channelId;
        OperationId = Guid.CreateVersion7();
    }

    /// <summary>La copia anterior interpreta PendingDeletion como permiso para borrar todos los idiomas.
    /// El nuevo retiro no publica esa marca y conserva el ID exacto que se puede retirar.</summary>
    public void RequestRemoval(DateTime nowUtc)
    {
        IsUnowned = true;
        OperationId = Guid.CreateVersion7();
        SubmittedAtUtc = null;
        RemovalRequestedAtUtc = UpdatedAtUtc = nowUtc;
    }

    public void MoveToChannel(Guid channelId) => SourceChannelId = channelId;

    public void Begin(DateTime nowUtc)
    {
        StartedAtUtc = UpdatedAtUtc = nowUtc;
    }

    /// <summary>El alta sale ahora hacia Meta. La reserva vuelve a empezar: comparar antes con lo que hay en Meta pudo gastar una parte.</summary>
    public void ConfirmSubmission(uint version, DateTime nowUtc)
    {
        SourceVersion = version;
        SubmittedAtUtc = StartedAtUtc = nowUtc;
    }

    public void Release() => StartedAtUtc = null;

    public void RequireReview(string reason, DateTime nowUtc)
    {
        IsUnowned = true;
        PendingDeletion = false;
        OperationId = null;
        StartedAtUtc = null;
        ReviewReason = reason;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Su organización volvió a conectar la cuenta: sale de la revisión que dejó la desconexión y sigue por ese número. Lo ya emitido
    /// vuelve a ser propio. Un alta o un retiro a medias se retoma con otra operación, que concilia con Meta antes de repetir el pedido.
    /// </summary>
    public void ResumeAfterReconnection(Guid channelId, DateTime nowUtc)
    {
        if (ReviewReason != AccountDisconnected) throw new InvalidOperationException("Only what a disconnection stopped can be resumed.");
        ReviewReason = null;
        SourceChannelId = channelId;
        if (MetaTemplateId is not null && RemovalRequestedAtUtc is null) IsUnowned = false;
        else OperationId = Guid.CreateVersion7();
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Registra la variante recién emitida por la aplicación en esa cuenta de Meta.</summary>
    public void RecordIssued(string? metaTemplateId, WhatsAppTemplateStatus? status, WhatsAppTemplateCategory? category,
        string? rejectionReason, DateTime nowUtc, WhatsAppTemplateHeaderFormat? headerFormat = null)
    {
        OperationId = null;
        StartedAtUtc = null;
        IsUnowned = false;
        PendingDeletion = false;
        Apply(metaTemplateId, status, category, rejectionReason, nowUtc);
        ReadHeader(headerFormat);
    }

    /// <summary>Marca que la plantilla local se borró pero Meta todavía no confirmó su baja en esta cuenta.</summary>
    public void MarkPendingDeletion(DateTime nowUtc)
    {
        IsUnowned = true;
        PendingDeletion = true;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Aplica lo que vino de Meta; lo que no vino queda como estaba. El estado y la categoría llevan cada uno su hora: lo que
    /// llega con <paramref name="occurredAtUtc"/> anterior a la última aplicada de su tipo no se aplica, y si no queda nada que
    /// aplicar devuelve false (un aviso viejo que llegó tarde, KAN-676). Sin hora, se aplica como llega y no la mueve.
    /// </summary>
    public bool Apply(string? metaTemplateId, WhatsAppTemplateStatus? status, WhatsAppTemplateCategory? category, string? rejectionReason,
        DateTime nowUtc, DateTime? occurredAtUtc = null)
    {
        // Un aviso sin estado ni categoría (solo el id) se ordena como un estado.
        var statusFresh = (status is not null || category is null) && !IsOlder(occurredAtUtc, StatusEventAtUtc);
        var categoryFresh = category is not null && !IsOlder(occurredAtUtc, CategoryEventAtUtc);
        if (!statusFresh && !categoryFresh) return false;
        if (metaTemplateId is { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier }) MetaTemplateId = metaTemplateId;
        if (statusFresh)
        {
            if (status is { } next)
            {
                Status = next;
                RejectionReason = next == WhatsAppTemplateStatus.Rejected && rejectionReason is { Length: > 0 and <= TextLimits.ShortName }
                    ? rejectionReason : null;
            }
            if (occurredAtUtc is { } at) StatusEventAtUtc = at;
        }
        if (categoryFresh)
        {
            Category = category!.Value;
            if (occurredAtUtc is { } at) CategoryEventAtUtc = at;
        }
        UpdatedAtUtc = nowUtc;
        return true;
    }

    /// <summary>Un estado de Meta (también el borrado) anterior al último aplicado: llegó tarde y no se aplica (KAN-676).</summary>
    public bool IsStatusOlderThanApplied(DateTime? occurredAtUtc) => IsOlder(occurredAtUtc, StatusEventAtUtc);

    private static bool IsOlder(DateTime? occurredAtUtc, DateTime? lastAppliedAtUtc) =>
        occurredAtUtc is { } at && lastAppliedAtUtc is { } last && at < last;

    /// <summary>La sincronización lee componentes; los webhooks de estado no modifican el encabezado.</summary>
    public void ReadHeader(WhatsAppTemplateHeaderFormat? headerFormat) => HeaderFormat = headerFormat;
}
