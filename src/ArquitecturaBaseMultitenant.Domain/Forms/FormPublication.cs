using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un intento durable de publicación de una <see cref="FormVersion"/> en el canal (E14, §3, §4 y §6.4). Solo puede haber una
/// publicación abierta por formulario (<c>UniqueKeys.FormPublicationOpen</c>).
/// </summary>
public sealed class FormPublication : Entity, ITenantOwned, IVersioned
{
    private FormPublication() { }

    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid VersionId { get; private set; }
    public FormPublicationState State { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? Issues { get; private set; }
    public string? FlowName { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }

    public bool IsOpen => State is not (FormPublicationState.Published or FormPublicationState.Failed);

    public static FormPublication Create(Guid definitionId, Guid versionId, Guid requestedByUserId, DateTime requestedAtUtc)
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        if (versionId == Guid.Empty) throw new ArgumentException("A version id is required.", nameof(versionId));
        if (requestedByUserId == Guid.Empty) throw new ArgumentException("A requesting user id is required.", nameof(requestedByUserId));
        if (requestedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(requestedAtUtc));

        return new FormPublication
        {
            DefinitionId = definitionId,
            VersionId = versionId,
            State = FormPublicationState.Accepted,
            RequestedByUserId = requestedByUserId,
            RequestedAtUtc = requestedAtUtc,
        };
    }

    public void SetFlowName(string? flowName)
    {
        if (string.IsNullOrWhiteSpace(flowName)) return;
        var trimmed = flowName.Trim();
        if (trimmed.Length > FormsTextLimits.FlowName)
            throw new ArgumentException("The flow name exceeds its maximum length.", nameof(flowName));
        FlowName = trimmed;
    }

    public Result BeginPreparing()
    {
        if (State is FormPublicationState.Accepted or FormPublicationState.Preparing)
        {
            State = FormPublicationState.Preparing;
            return Result.Success();
        }

        return InvalidTransition();
    }

    public Result MarkPublishing()
    {
        if (State is FormPublicationState.Preparing or FormPublicationState.Publishing or FormPublicationState.Unconfirmed)
        {
            State = FormPublicationState.Publishing;
            ErrorCode = null;
            Issues = null;
            return Result.Success();
        }

        return InvalidTransition();
    }

    public Result MarkUnconfirmed(string? errorCode = null)
    {
        if (State is FormPublicationState.Preparing or FormPublicationState.Publishing or FormPublicationState.Unconfirmed)
        {
            State = FormPublicationState.Unconfirmed;
            ErrorCode = CleanErrorCode(errorCode);
            return Result.Success();
        }

        return InvalidTransition();
    }

    public Result RequireReview(string? errorCode = null)
    {
        if (State is FormPublicationState.Preparing or FormPublicationState.Publishing
            or FormPublicationState.Unconfirmed or FormPublicationState.NeedsReview)
        {
            State = FormPublicationState.NeedsReview;
            ErrorCode = CleanErrorCode(errorCode);
            return Result.Success();
        }

        return InvalidTransition();
    }

    public Result BeginActivation()
    {
        if (State is FormPublicationState.Preparing or FormPublicationState.Publishing
            or FormPublicationState.Unconfirmed or FormPublicationState.NeedsReview
            or FormPublicationState.ActivationPending)
        {
            State = FormPublicationState.ActivationPending;
            return Result.Success();
        }

        return InvalidTransition();
    }

    public Result CompleteActivation(FormDefinitionState definitionState, DateTime completedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(definitionState);
        if (definitionState.DefinitionId != DefinitionId)
            throw new InvalidOperationException("The state row belongs to another form definition.");
        if (completedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(completedAtUtc));
        if (State != FormPublicationState.ActivationPending) return InvalidTransition();

        definitionState.Activate(VersionId);
        State = FormPublicationState.Published;
        ErrorCode = null;
        Issues = null;
        CompletedAtUtc = completedAtUtc;
        return Result.Success();
    }

    /// <summary>Pasa por <see cref="FormPublicationState.ActivationPending"/>, activa la versión en el estado y cierra en <see cref="FormPublicationState.Published"/> (§6.4).</summary>
    public Result PublishAndActivate(FormDefinitionState definitionState, DateTime completedAtUtc)
    {
        var begun = BeginActivation();
        return begun.IsFailure ? begun : CompleteActivation(definitionState, completedAtUtc);
    }

    public Result PublishInApp(FormDefinitionState definitionState, DateTime completedAtUtc)
    {
        if (State != FormPublicationState.Accepted) return InvalidTransition();
        State = FormPublicationState.ActivationPending;
        return CompleteActivation(definitionState, completedAtUtc);
    }

    public Result Fail(string? errorCode, string? issuesJson, DateTime completedAtUtc)
    {
        if (completedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(completedAtUtc));
        if (State is FormPublicationState.Accepted or FormPublicationState.Preparing
            or FormPublicationState.Publishing or FormPublicationState.Unconfirmed or FormPublicationState.NeedsReview)
        {
            State = FormPublicationState.Failed;
            ErrorCode = CleanErrorCode(errorCode);
            Issues = string.IsNullOrWhiteSpace(issuesJson) ? null : issuesJson;
            CompletedAtUtc = completedAtUtc;
            return Result.Success();
        }

        return InvalidTransition();
    }

    /// <summary>«Salió» o «No salió» sobre una publicación en <see cref="FormPublicationState.NeedsReview"/> (decisión 175 y §6.4).</summary>
    public Result Resolve(bool published, FormDefinitionState definitionState, Guid resolvedByUserId, DateTime resolvedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(definitionState);
        if (definitionState.DefinitionId != DefinitionId)
            throw new InvalidOperationException("The state row belongs to another form definition.");
        if (resolvedByUserId == Guid.Empty) throw new ArgumentException("A resolving user id is required.", nameof(resolvedByUserId));
        if (resolvedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(resolvedAtUtc));
        if (State != FormPublicationState.NeedsReview) return FormPublicationErrors.NotResolvable;

        ResolvedByUserId = resolvedByUserId;
        ResolvedAtUtc = resolvedAtUtc;

        if (published)
        {
            return PublishAndActivate(definitionState, resolvedAtUtc);
        }

        State = FormPublicationState.Failed;
        CompletedAtUtc = resolvedAtUtc;
        return Result.Success();
    }

    /// <summary>«Descartar esta publicación», solo para una en <see cref="FormPublicationState.Unconfirmed"/> (decisión 225 y §6.4).</summary>
    public Result Discard(Guid discardedByUserId, DateTime discardedAtUtc)
    {
        if (discardedByUserId == Guid.Empty) throw new ArgumentException("A discarding user id is required.", nameof(discardedByUserId));
        if (discardedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(discardedAtUtc));
        if (State != FormPublicationState.Unconfirmed) return FormPublicationErrors.NotDiscardable;

        State = FormPublicationState.Failed;
        ResolvedByUserId = discardedByUserId;
        ResolvedAtUtc = discardedAtUtc;
        CompletedAtUtc = discardedAtUtc;
        return Result.Success();
    }

    private static string? CleanErrorCode(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode)) return null;
        var trimmed = errorCode.Trim();
        if (trimmed.Length > FormsTextLimits.PublicationErrorCode)
            throw new ArgumentException("The error code exceeds its maximum length.", nameof(errorCode));
        return trimmed;
    }

    private static Result InvalidTransition() => FormPublicationErrors.NotResolvable;
}
