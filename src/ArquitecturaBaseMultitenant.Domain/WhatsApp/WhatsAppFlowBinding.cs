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
/// retirada; «Sin confirmar» se consulta por id antes de repetir, y después del cuarto rechazo o de unos tres días sin poder confirmarlo
/// queda «No se pudo».
/// </summary>
public enum WhatsAppFlowDeprecationState
{
    Pending,
    Uncertain,
    Deprecated,
    NeedsAttention,
}

/// <summary>
/// Lo que se sabe de un intento de deprecar en Meta, ya clasificado (E17, B10): <see cref="Deprecated"/> si Meta lo confirma o la
/// consulta lo ve deprecado; <see cref="Rejected"/> si la consulta lo ve en otro estado o no hay con qué llamar; <see cref="Uncertain"/>
/// si no se sabe (5xx, 429, tiempo agotado, cuerpo ilegible).
/// </summary>
public enum WhatsAppFlowDeprecationOutcome
{
    Deprecated,
    Rejected,
    Uncertain,
}

/// <summary>Límites publicados por Meta para el perfil estático con datos iniciales de WhatsApp Flows (E14, §14).</summary>
public static class WhatsAppFlowLimits
{
    public const string PreviousProfile = "flow-static-7.3-r9";
    public const string Profile = "flow-static-7.3-r10";
    public const string LogicProfile = "flow-static-7.3-r11";
    public const string EmailProfile = "flow-static-7.3-r12";
    public const string PrefillProfile = "flow-static-7.3-r13";
    public const string DocumentProfile = "flow-static-7.3-r14";
    public const string FlowJsonVersion = "7.3";
    public const string ScreenId = "FORM";

    public const int FlowName = 80;
    public const int ScreenTitle = 80;
    public const int SubmitButton = 35;
    public const int SectionTitle = 80;

    public const int LabelDefault = 20;
    public const int LabelExtended = 30;
    public const int LabelDate = 40;
    public const int LabelFile = 80;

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
    public const int MaxResponseBytesWithFiles = 64 * 1024;
    public const int MaxLogicResponseFields = 450;
    public const int BytesPerFileReference = 2048;
    public const int BytesPerKiB = 1024;
    public const int MaxPickerFileBytes = 25 * BytesPerKiB * BytesPerKiB;
    public const int ContentHashLength = 64;
    public const int ErrorCode = 120;
    public const int FlowTokenMaxLength = 128;
    public const int FlowCtaMaxLength = 20;

    public static bool IsValidPickerFileSize(int bytes) =>
        bytes is >= BytesPerKiB and <= MaxPickerFileBytes && bytes % BytesPerKiB == 0;

    public static bool IsPrefillProfile(string profile) => profile is PrefillProfile or DocumentProfile;

    public static bool IsLogicProfile(string profile) => profile is LogicProfile or EmailProfile || IsPrefillProfile(profile);
}

/// <summary>
/// Vínculo durable entre una versión sellada de formulario y el Flow publicado en una cuenta WABA de la organización (E14, §3, §6.4 y §14).
/// Antes de cada POST a Meta se commitea <see cref="WhatsAppFlowBindingState.InFlight"/>, y ante una duda se verifica sin repetir un POST.
/// </summary>
public sealed class WhatsAppFlowBinding : Entity, ITenantOwned
{
    // Las esperas entre un rechazo y el intento siguiente (E17, §Deprecar los Flows en Meta): el tope sale de acá, así no hay dos.
    private static readonly TimeSpan[] RejectionWaits = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30)];

    /// <summary>Intentos de deprecar antes de quedar «No se pudo»: uno más que las esperas entre ellos (E17, §Deprecar los Flows en Meta).</summary>
    public static int MaxDeprecationAttempts => RejectionWaits.Length + 1;

    // Lo que no se supo cómo terminó se vuelve a consultar cada vez más espaciado, de 5 minutos a 6 horas, durante unos tres días.
    private static readonly TimeSpan[] UnconfirmedWaits = [.. BuildUnconfirmedWaits()];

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
    // (se commitea antes de llamar a Meta), la próxima revisión y los rechazos, que esperan 5, 15 y 30 minutos. Los turnos que no se
    // rechazaron ni confirmaron el retiro son los que no se supo cómo terminaron.
    public WhatsAppFlowDeprecationState? DeprecationState { get; private set; }
    public bool DeprecationInFlight { get; private set; }
    public long DeprecationFence { get; private set; }
    public DateTime? DeprecationLeaseExpiresAtUtc { get; private set; }
    public DateTime? DeprecationNextCheckAtUtc { get; private set; }
    public DateTime? DeprecatedAtUtc { get; private set; }
    public int DeprecationFailureCount { get; private set; }

    /// <summary>
    /// Si el Flow pudo quedar publicado en Meta (E17, 225): uno publicado, o el de una publicación que falló o se descartó después de
    /// pedir publicarlo, sin saber si salió. Solo esos se deprecan; uno que no llegó a pedir publicarse no tiene nada que retirar.
    /// </summary>
    public bool MayBePublishedInMeta => MetaFlowId is not null
        && (State == WhatsAppFlowBindingState.Published
            || (State == WhatsAppFlowBindingState.Failed
                && Step is WhatsAppFlowPublicationStep.Publish or WhatsAppFlowPublicationStep.Verify));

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
        // La copia pudo perder el lease después de leer Accepted. Bajo el lock debe seguir siendo su mismo paso.
        // Validate es el nombre histórico del paso de carga y validación del JSON en Meta.
        var expected = Step == WhatsAppFlowPublicationStep.Validate ? WhatsAppFlowPublicationStep.Upload : Step;
        if (State != WhatsAppFlowBindingState.Accepted || expected != step)
            return Error.Conflict("WhatsApp.Flow.BindingClosed", "The flow publication step is no longer available.");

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

    /// <summary>
    /// Forms dijo que la versión ya no se usa: el Flow publicado pasa a <see cref="WhatsAppFlowDeprecationState.Pending"/> y se mira
    /// enseguida. El de una publicación que falló o se descartó sin saber si salió pasa a «Sin confirmar», así primero se consulta en
    /// Meta. Si ya estaba marcado no cambia nada, así repetir la marca no reinicia los intentos.
    /// </summary>
    public Result MarkRetired(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (!MayBePublishedInMeta) return WhatsAppErrors.FlowBindingStaleFence;
        if (DeprecationState is not null) return Result.Success();

        DeprecationState = State == WhatsAppFlowBindingState.Published
            ? WhatsAppFlowDeprecationState.Pending
            : WhatsAppFlowDeprecationState.Uncertain;
        DeprecationNextCheckAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Forms dijo que la versión se sigue usando: no hace falta volver a mirarla hasta que su formulario cambie. Le saca la fecha que le
    /// dejaba la versión anterior de la Api, que la miraba cada 15 minutos.
    /// </summary>
    public void KeepInUse(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (DeprecationState is not null || DeprecationNextCheckAtUtc is null) return;
        DeprecationNextCheckAtUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Corre la próxima mirada de un binding que todavía no se depreca al último vencimiento, si quedan sesiones vigentes. No toca uno con
    /// un turno en curso, deprecado o que ya necesita revisión.
    /// </summary>
    public Result DeferDeprecationCheck(DateTime nextCheckAtUtc, DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        RequireUtc(nextCheckAtUtc);
        if (!MayBePublishedInMeta || DeprecationInFlight
            || DeprecationState is WhatsAppFlowDeprecationState.Deprecated or WhatsAppFlowDeprecationState.NeedsAttention)
            return WhatsAppErrors.FlowBindingStaleFence;

        DeprecationNextCheckAtUtc = nextCheckAtUtc;
        UpdatedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Reserva el turno siguiente antes de llamar a Meta (se commitea antes de la llamada): <see cref="DeprecationInFlight"/>, el número
    /// de turno y su vencimiento. Un turno abandonado y vencido pasa antes a «Sin confirmar», así el que sigue consulta antes de repetir.
    /// </summary>
    public Result<long> ReserveDeprecation(DateTime nowUtc, TimeSpan leaseDuration)
    {
        RequireUtc(nowUtc);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leaseDuration, TimeSpan.Zero);

        ExpireDeprecationLease(nowUtc);
        if (!MayBePublishedInMeta || DeprecationInFlight
            || DeprecationState is not (WhatsAppFlowDeprecationState.Pending or WhatsAppFlowDeprecationState.Uncertain)
            || DeprecationNextCheckAtUtc > nowUtc || DeprecationFence == long.MaxValue)
            return WhatsAppErrors.FlowBindingStaleFence;

        DeprecationFence++;
        DeprecationInFlight = true;
        DeprecationLeaseExpiresAtUtc = nowUtc.Add(leaseDuration);
        // Un turno abandonado vale como uno que no se supo cómo terminó: el binding vuelve a la vista con la espera que le toca, y nunca
        // antes de que venza su reserva.
        DeprecationNextCheckAtUtc = UnconfirmedWait > leaseDuration ? nowUtc.Add(UnconfirmedWait.Value) : DeprecationLeaseExpiresAtUtc;
        UpdatedAtUtc = nowUtc;
        return DeprecationFence;
    }

    /// <summary>
    /// Guarda lo que pasó en Meta con el turno que lo pidió. Un turno viejo (otro número o su reserva vencida) no escribe. Cada rechazo
    /// espera 5, 15 y 30 minutos, y el cuarto deja <see cref="WhatsAppFlowDeprecationState.NeedsAttention"/>; lo incierto queda «Sin
    /// confirmar» sin contar como rechazo, se mira a los 5 minutos y después cada vez más espaciado, y a los tres días queda igual.
    /// </summary>
    public Result CompleteDeprecation(long fence, WhatsAppFlowDeprecationOutcome outcome, DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if (!MayBePublishedInMeta || !DeprecationInFlight || DeprecationFence != fence
            || !(DeprecationLeaseExpiresAtUtc > nowUtc))
            return WhatsAppErrors.FlowBindingStaleFence;

        switch (outcome)
        {
            case WhatsAppFlowDeprecationOutcome.Deprecated:
                DeprecationState = WhatsAppFlowDeprecationState.Deprecated;
                DeprecatedAtUtc = nowUtc;
                DeprecationNextCheckAtUtc = null;
                break;
            case WhatsAppFlowDeprecationOutcome.Rejected:
                DeprecationFailureCount++;
                var exhausted = DeprecationFailureCount >= MaxDeprecationAttempts;
                DeprecationState = exhausted ? WhatsAppFlowDeprecationState.NeedsAttention : WhatsAppFlowDeprecationState.Pending;
                DeprecationNextCheckAtUtc = exhausted ? null : nowUtc.Add(RejectionWaits[DeprecationFailureCount - 1]);
                break;
            default:
                LeaveUnconfirmed(nowUtc.Add(UnconfirmedWait ?? TimeSpan.Zero));
                break;
        }

        DeprecationInFlight = false;
        DeprecationLeaseExpiresAtUtc = null;
        UpdatedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Un turno en curso cuya reserva venció no se sabe cómo terminó: pasa a «Sin confirmar» y queda a la vista para consultarlo por id
    /// antes de repetir, o a «No se pudo» si ya se abandonaron todos los que había. Devuelve si lo venció.
    /// </summary>
    public bool ExpireDeprecationLease(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (!DeprecationInFlight || DeprecationLeaseExpiresAtUtc > nowUtc) return false;

        LeaveUnconfirmed(nowUtc);
        DeprecationInFlight = false;
        DeprecationLeaseExpiresAtUtc = null;
        UpdatedAtUtc = nowUtc;
        return true;
    }

    // Lo que espera el turno en curso si no se sabe cómo termina, o null si ya se agotó el plazo. DeprecationFence ya lo cuenta, y los
    // rechazados tienen su propio tope.
    private TimeSpan? UnconfirmedWait => DeprecationFence - DeprecationFailureCount is var turn && turn <= UnconfirmedWaits.Length
        ? UnconfirmedWaits[turn - 1]
        : null;

    private void LeaveUnconfirmed(DateTime nextCheckAtUtc)
    {
        var exhausted = UnconfirmedWait is null;
        DeprecationState = exhausted ? WhatsAppFlowDeprecationState.NeedsAttention : WhatsAppFlowDeprecationState.Uncertain;
        DeprecationNextCheckAtUtc = exhausted ? null : nextCheckAtUtc;
    }

    private static IEnumerable<TimeSpan> BuildUnconfirmedWaits()
    {
        var longest = TimeSpan.FromHours(6);
        var wait = TimeSpan.FromMinutes(5);
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromDays(3); waited += wait, wait = wait * 2 < longest ? wait * 2 : longest)
            yield return wait;
    }

    private static void RequireUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(value));
    }

    private static string? NormalizeErrorCode(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode)) return null;
        var trimmed = errorCode.Trim();
        return trimmed.Length <= WhatsAppFlowLimits.ErrorCode ? trimmed : trimmed[..WhatsAppFlowLimits.ErrorCode];
    }
}
