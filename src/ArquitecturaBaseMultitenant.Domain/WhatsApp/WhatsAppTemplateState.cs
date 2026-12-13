using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Lo que Meta dice de una plantilla (nombre e idioma) en una cuenta de WhatsApp: estado, categoría y motivo del rechazo.
/// Es global, como los números: lo escriben el webhook y la sincronización sin entrar a una organización, y cada una lee
/// solo el de las cuentas de sus números. El motivo es el código de Meta (INVALID_FORMAT); nunca un texto libre.
/// </summary>
public sealed class WhatsAppTemplateState : Entity
{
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
    public bool PendingDeletion { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    /// <summary>
    /// La hora de Meta del último estado aplicado (la de la entrada del webhook, o la de la lista entera de la sincronización):
    /// Meta no garantiza el orden y uno más viejo no pisa lo guardado (KAN-676). Null hasta el primero que la trae.
    /// </summary>
    public DateTime? StatusEventAtUtc { get; private set; }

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

    /// <summary>Registra la variante recién emitida por la aplicación en esa cuenta de Meta.</summary>
    public void RecordIssued(string? metaTemplateId, WhatsAppTemplateStatus? status, WhatsAppTemplateCategory? category,
        string? rejectionReason, DateTime nowUtc, WhatsAppTemplateHeaderFormat? headerFormat = null)
    {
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
    /// Aplica lo que vino de Meta; lo que no vino queda como estaba. Con <paramref name="occurredAtUtc"/> anterior al último
    /// aplicado no cambia nada y devuelve false: es un aviso viejo que llegó tarde (KAN-676).
    /// </summary>
    public bool Apply(string? metaTemplateId, WhatsAppTemplateStatus? status, WhatsAppTemplateCategory? category, string? rejectionReason,
        DateTime nowUtc, DateTime? occurredAtUtc = null)
    {
        if (IsOlderThanApplied(occurredAtUtc)) return false;
        if (occurredAtUtc is { } at) StatusEventAtUtc = at;
        if (metaTemplateId is { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier }) MetaTemplateId = metaTemplateId;
        if (status is { } next)
        {
            Status = next;
            RejectionReason = next == WhatsAppTemplateStatus.Rejected && rejectionReason is { Length: > 0 and <= TextLimits.ShortName }
                ? rejectionReason : null;
        }
        if (category is { } kind) Category = kind;
        UpdatedAtUtc = nowUtc;
        return true;
    }

    /// <summary>Un aviso de Meta anterior al último aplicado: llegó tarde y no se aplica (KAN-676).</summary>
    public bool IsOlderThanApplied(DateTime? occurredAtUtc) =>
        occurredAtUtc is { } at && StatusEventAtUtc is { } last && at < last;

    /// <summary>La sincronización lee componentes; los webhooks de estado no modifican el encabezado.</summary>
    public void ReadHeader(WhatsAppTemplateHeaderFormat? headerFormat) => HeaderFormat = headerFormat;
}
