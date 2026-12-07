using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Pasos durables de la publicación de un Flow en una cuenta de WhatsApp Business (E14, §3 y §6.4).</summary>
public enum WhatsAppFlowPublicationStep
{
    Create,
    Upload,
    Validate,
    Publish,
    Verify,
}

/// <summary>Estado durable del vínculo de un Flow por versión y cuenta de WhatsApp Business (E14, §3 y §6.4).</summary>
public enum WhatsAppFlowBindingState
{
    Accepted,
    InFlight,
    Uncertain,
    Published,
    Failed,
}

/// <summary>
/// Estado de la deprecación en Meta del Flow de un binding cuya versión ya no se usa (E17, §Datos). Null mientras la versión no se marcó
/// retirada; «Sin confirmar» se consulta por id antes de repetir, y después del cuarto rechazo queda «No se pudo».
/// </summary>
public enum WhatsAppFlowDeprecationState
{
    Pending,
    Uncertain,
    Deprecated,
    NeedsAttention,
}

/// <summary>Límites publicados por Meta para el perfil estático con datos iniciales de WhatsApp Flows (E14, §14).</summary>
public static class WhatsAppFlowLimits
{
    public const string Profile = "flow-static-7.3-r9";
    public const string FlowJsonVersion = "7.3";
    public const string ScreenId = "FORM";

    public const int FlowName = 80;
    public const int ScreenTitle = 80;
    public const int SubmitButton = 35;
    public const int SectionTitle = 80;

    public const int LabelDefault = 20;
    public const int LabelExtended = 30;
    public const int LabelDate = 40;

    public const int HelpDefault = 80;
    public const int HelpExtended = 300;

    public const int OptionTitle = 30;
    public const int OptionDetail = 300;
    public const int MaxNumberChars = 60;

    public const int MaxQuestions = 40;
    public const int MaxChoiceOptions = 50;
    public const int MaxMultiChoiceOptions = 20;
    public const int MaxScreenComponents = 50;
    public const int MaxFlowJsonBytes = 1_048_576;
    public const int MaxResponseBytes = 16_384;
    public const int ContentHashLength = 64;
    public const int ErrorCode = 120;
    public const int FlowTokenMaxLength = 128;
    public const int FlowCtaMaxLength = 20;
}

/// <summary>
/// Vínculo durable entre una versión sellada de formulario y el Flow publicado en una cuenta WABA de la organización (E14, §3, §6.4 y §14).
/// Antes de cada POST a Meta se commitea <see cref="WhatsAppFlowBindingState.InFlight"/>, y ante una duda se verifica sin repetir un POST.
/// </summary>
public sealed class WhatsAppFlowBinding : Entity, ITenantOwned
{
    private WhatsAppFlowBinding() { }

    public Guid TenantId { get; private set; }
    public Guid PublicationId { get; private set; }
    public Guid VersionId { get; private set; }
    public string WabaId { get; private set; } = string.Empty;
    public string? MetaFlowId { get; private set; }
    public string FlowName { get; private set; } = string.Empty;
    public WhatsAppFlowPublicationStep Step { get; private set; }
    public WhatsAppFlowBindingState State { get; private set; }
    public string Profile { get; private set; } = string.Empty;
    public string FlowJsonHash { get; private set; } = string.Empty;
    public string FieldMap { get; private set; } = string.Empty;
    public string? ErrorCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? PublishedAtUtc { get; private set; }

    // La deprecación del Flow en Meta (E17, §Datos): la reserva con su número de turno, el aviso de que una llamada está en curso
    // (se commitea antes de llamar a Meta), la próxima revisión y los rechazos, que esperan 5, 15 y 30 minutos.
    public WhatsAppFlowDeprecationState? DeprecationState { get; private set; }
    public bool DeprecationInFlight { get; private set; }
    public long DeprecationFence { get; private set; }
    public DateTime? DeprecationLeaseExpiresAtUtc { get; private set; }
    public DateTime? DeprecationNextCheckAtUtc { get; private set; }
    public DateTime? DeprecatedAtUtc { get; private set; }
    public int DeprecationFailureCount { get; private set; }

    public static WhatsAppFlowBinding Create(
        Guid publicationId,
        Guid versionId,
        string wabaId,
        string flowName,
        string profile,
        string flowJsonHash,
        string fieldMap,
        DateTime nowUtc)
    {
        if (publicationId == Guid.Empty) throw new ArgumentException("A publication id is required.", nameof(publicationId));
        if (versionId == Guid.Empty) throw new ArgumentException("A version id is required.", nameof(versionId));
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowName);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowJsonHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldMap);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));

        var trimmedWaba = wabaId.Trim();
        var trimmedName = flowName.Trim();
        var trimmedProfile = profile.Trim();
        var trimmedHash = flowJsonHash.Trim();

        if (trimmedWaba.Length > WhatsAppTextLimits.MetaIdentifier)
            throw new ArgumentException("WabaId exceeds maximum length.", nameof(wabaId));
        if (trimmedName.Length > WhatsAppFlowLimits.FlowName)
            throw new ArgumentException("FlowName exceeds maximum length.", nameof(flowName));
        if (trimmedProfile.Length > TextLimits.ShortName)
            throw new ArgumentException("Profile exceeds maximum length.", nameof(profile));
        if (trimmedHash.Length != WhatsAppFlowLimits.ContentHashLength)
            throw new ArgumentException("FlowJsonHash must be a 64-char SHA-256 hex digest.", nameof(flowJsonHash));

        return new WhatsAppFlowBinding
        {
            PublicationId = publicationId,
            VersionId = versionId,
            WabaId = trimmedWaba,
            FlowName = trimmedName,
            Step = WhatsAppFlowPublicationStep.Create,
            State = WhatsAppFlowBindingState.Accepted,
            Profile = trimmedProfile,
            FlowJsonHash = trimmedHash,
            FieldMap = fieldMap,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
    }

    /// <summary>Marca el paso como <see cref="WhatsAppFlowBindingState.InFlight"/> antes de ejecutar un POST hacia Meta (§6.4).</summary>
    public Result BeginStep(WhatsAppFlowPublicationStep step, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (!Enum.IsDefined(step)) throw new ArgumentOutOfRangeException(nameof(step));
        if (State is WhatsAppFlowBindingState.Published or WhatsAppFlowBindingState.Failed)
            return Error.Conflict("WhatsApp.Flow.BindingClosed", "The flow binding is already closed.");

        Step = step;
        State = WhatsAppFlowBindingState.InFlight;
        ErrorCode = null;
        UpdatedAtUtc = nowUtc;
        return Result.Success();
    }

    public void RecordMetaFlowId(string metaFlowId, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        var trimmed = metaFlowId.Trim();
        if (trimmed.Length > WhatsAppTextLimits.MetaIdentifier)
            throw new ArgumentException("MetaFlowId exceeds maximum length.", nameof(metaFlowId));
        MetaFlowId = trimmed;
        UpdatedAtUtc = nowUtc;
    }

    public void AdvanceTo(WhatsAppFlowPublicationStep nextStep, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (!Enum.IsDefined(nextStep)) throw new ArgumentOutOfRangeException(nameof(nextStep));
        Step = nextStep;
        State = WhatsAppFlowBindingState.Accepted;
        ErrorCode = null;
        UpdatedAtUtc = nowUtc;
    }

    public void MarkUncertain(WhatsAppFlowPublicationStep step, string? errorCode, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (!Enum.IsDefined(step)) throw new ArgumentOutOfRangeException(nameof(step));
        Step = step;
        State = WhatsAppFlowBindingState.Uncertain;
        ErrorCode = NormalizeErrorCode(errorCode);
        UpdatedAtUtc = nowUtc;
    }

    public void MarkPublished(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        Step = WhatsAppFlowPublicationStep.Verify;
        State = WhatsAppFlowBindingState.Published;
        ErrorCode = null;
        UpdatedAtUtc = nowUtc;
        PublishedAtUtc ??= nowUtc;
    }

    public void MarkFailed(WhatsAppFlowPublicationStep step, string? errorCode, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (!Enum.IsDefined(step)) throw new ArgumentOutOfRangeException(nameof(step));
        Step = step;
        State = WhatsAppFlowBindingState.Failed;
        ErrorCode = NormalizeErrorCode(errorCode);
        UpdatedAtUtc = nowUtc;
    }

    private static string? NormalizeErrorCode(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode)) return null;
        var trimmed = errorCode.Trim();
        return trimmed.Length <= WhatsAppFlowLimits.ErrorCode ? trimmed : trimmed[..WhatsAppFlowLimits.ErrorCode];
    }
}
