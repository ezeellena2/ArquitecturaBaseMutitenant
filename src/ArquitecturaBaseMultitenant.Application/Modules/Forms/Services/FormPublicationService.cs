using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Comprobar y publicar un formulario en el canal estructurado, consultar su estado, resolver «Salió»/«No salió» y descartar una
/// publicación sin confirmar (E14, §6.3, §6.4 y B5). Las llamadas externas corren fuera de la UoW. Publicar uno dado de baja es
/// reactivarlo (E17): no hay <see cref="FormPublicationErrors.NothingToPublish"/>, y sigue dado de baja hasta que se activa la versión.
/// </summary>
internal sealed partial class FormPublicationService(
    IFormReader reader,
    IFormPublicationRepository repository,
    FormVersionCreator versionCreator,
    FormDetailBuilder details,
    IStructuredFormChannel channel,
    FormPublicationChannelGuard channelGuard,
    FormPublicationPolicy publicationPolicy,
    ICurrentUser currentUser,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormPublicationService> logger) : IFormPublicationService
{
    public Task<Result<PublicationCheckResponse>> CheckAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PublicationCheckResponse>(logger, clock, "CheckFormPublication", async () =>
        {
            var context = await reader.FindPublicationCheckContextAsync(formId, cancellationToken);
            if (context is null) return FormDefinitionErrors.NotFound;

            var draft = FormDraft.FromJson(context.DraftJson);
            var activeQuestions = context.ActiveVersion is null
                ? null
                : FormDraft.QuestionsFromJson(context.ActiveVersion.QuestionsJson);
            var nextVersionNumber = context.LastVersionNumber + 1;

            var hasConnectedNumber = channel.IsAvailable && await channel.HasConnectedNumberAsync(cancellationToken);
            var appOnly = draft.AppOnly || !hasConnectedNumber;
            var draftCheck = await publicationPolicy.CheckDraftAsync(context.Id, context.Name, context.Prefix, draft,
                nextVersionNumber, activeQuestions, cancellationToken, appOnly);
            if (draftCheck.Failure is { Code: FormDraftErrors.TooManyFilesCode or FormPublicationErrors.FilesUnavailableCode } filesError)
                return filesError;

            var hasAccountWithoutFlow = !appOnly && context.ActiveVersion is { } active
                && (active.AppOnly || await channel.HasAccountWithoutFlowAsync(active.Id, cancellationToken));

            // Los Flows de uno dado de baja no se recuperan: reactivarlo publica una versión nueva aunque el borrador no cambie (E17).
            var hasContentToPublish = context.ActiveVersion is null
                || context.IsDeactivated
                || context.ActiveVersion.AppOnly != appOnly
                || !string.Equals(draftCheck.ContentHash, context.ActiveVersion.ContentHash, StringComparison.Ordinal)
                || hasAccountWithoutFlow;

            var canPublish = draftCheck.Issues.Count == 0
                && (hasConnectedNumber || draft.Audience != FormAudience.Customers)
                && context.OpenPublicationId is null
                && hasContentToPublish;

            return new PublicationCheckResponse(
                draftCheck.ContentHash,
                canPublish,
                nextVersionNumber,
                hasConnectedNumber,
                hasAccountWithoutFlow,
                draftCheck.Issues,
                draftCheck.Changes,
                !hasConnectedNumber && draft.Audience != FormAudience.Customers
                    ? [.. draftCheck.Warnings.Take(FormRecipientFilterLimits.MaxPublicationWarnings - 1),
                        new FormPublicationWarningResponse(null, FormPublicationWarningCode.NoConnectedNumber, null, null, null, null, null)]
                    : draftCheck.Warnings,
                // La numeración sigue también al reactivar: la próxima respuesta es la siguiente a la última emitida (E17).
                FormRecord.FormatDisplayNumber(context.Prefix, context.LastRecordNumber + 1),
                // Publicar uno dado de baja lo reactiva: el diálogo lo dice y lo devuelve en reactivate (revisión de la E17).
                context.IsDeactivated,
                draftCheck.ComponentCount,
                appOnly && draft.Audience != FormAudience.Customers);
        });

    public Task<Result<FormPublicationAcceptedResponse>> CreateAsync(CreateFormPublicationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormPublicationAcceptedResponse>(logger, clock, "CreateFormPublication", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;

            Result<FormPublicationAcceptedResponse> created;
            try
            {
                created = await unitOfWork.ExecuteInTransactionAsync(
                    ct => CreateCoreAsync(request, ct),
                    CommitPolicy.OnSuccess,
                    cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPublicationOpen)
            {
                var openId = await reader.FindPublicationCheckContextAsync(request.FormId, cancellationToken) is { OpenPublicationId: { } existing }
                    ? existing
                    : Guid.Empty;
                return FormPublicationErrors.InProgress(openId);
            }

            if (created.IsSuccess)
            {
                LogPublicationAccepted(logger, request.FormId, created.Value.PublicationId);
            }

            return created;
        });
    }

    public Task<Result<FormPublicationResponse>> GetAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPublicationResponse>(logger, clock, "GetFormPublication", async () =>
        {
            if (!await reader.ExistsAsync(formId, cancellationToken)) return FormDefinitionErrors.NotFound;
            var stored = await reader.FindPublicationAsync(formId, publicationId, cancellationToken);
            if (stored is null) return FormPublicationErrors.NotFound;
            return await details.BuildPublicationAsync(stored, cancellationToken);
        });

    public Task<Result<FormPublicationResponse>> CheckPublicationAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPublicationResponse>(logger, clock, "RefreshFormPublication", async () =>
        {
            if (!await reader.ExistsAsync(formId, cancellationToken)) return FormDefinitionErrors.NotFound;
            var stored = await reader.FindPublicationAsync(formId, publicationId, cancellationToken);
            if (stored is null) return FormPublicationErrors.NotFound;

            if (stored.State is FormPublicationState.Published or FormPublicationState.Failed)
            {
                return await details.BuildPublicationAsync(stored, cancellationToken);
            }

            var admitted = await channelGuard.AdmitMetaCallAsync(cancellationToken);
            if (admitted.IsFailure) return admitted.Error;

            if (stored.State == FormPublicationState.Accepted)
            {
                return await details.BuildPublicationAsync(stored, cancellationToken);
            }

            // Fuera de toda UoW: solo consulta, nunca repite un POST (§6.4).
            var channelOutcome = await channel.GetPublicationAsync(publicationId, cancellationToken);
            var applied = await unitOfWork.ExecuteInTransactionAsync(
                ct => ApplyChannelOutcomeCoreAsync(publicationId, claimLeaseExpiresAtUtc: null, channelOutcome, ct),
                CommitPolicy.OnSuccess,
                cancellationToken);
            if (applied.IsFailure) return applied.Error;

            var refreshed = await reader.FindPublicationAsync(formId, publicationId, cancellationToken)
                ?? throw new InvalidOperationException("The form publication disappeared after refreshing its state.");
            return await details.BuildPublicationAsync(refreshed, cancellationToken);
        });

    public Task<Result<FormPublicationResponse>> ResolveAsync(ResolveFormPublicationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormPublicationResponse>(logger, clock, "ResolveFormPublication", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (currentUser.UserId is not { } userId || userId == Guid.Empty) return AccessErrors.Wrong;

            if (!await reader.ExistsAsync(request.FormId, cancellationToken)) return FormDefinitionErrors.NotFound;

            // Una sola resolución por publicación, tomada antes de leer el estado: el canal guarda su decisión antes que Formularios,
            // y la que pierde no llega a tocarlo. La otra responde como si ya estuviera resuelta.
            await using var resolving = await channelGuard.TryHoldResolutionAsync(request.PublicationId, cancellationToken);
            if (resolving is null) return FormPublicationErrors.NotResolvable;
            // Si el lugar se pierde antes de que el canal decida, otra resolución ya puede haber empezado: se corta (KAN-678).
            using var held = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, resolving.LeaseLost);
            var token = held.Token;

            var stored = await reader.FindPublicationAsync(request.FormId, request.PublicationId, token);
            if (stored is null) return FormPublicationErrors.NotFound;
            if (stored.State != FormPublicationState.NeedsReview) return FormPublicationErrors.NotResolvable;

            var published = request.Outcome == FormPublicationResolutionOutcome.Published;

            // Paso 2 (§6.4): fuera de toda UoW, el canal aplica la decisión en sus propios bindings sin tocar Meta.
            var channelResolved = await channel.ResolvePublicationAsync(request.PublicationId, published, token);
            if (channelResolved.IsFailure) return channelResolved.Error;

            // Paso 3 (§6.4): en su única UoW bajo el bloqueo de la fila de estado, cierra la publicación y activa la versión si salió.
            // Ya no se corta por el lugar perdido: el canal guardó su decisión, y cortar acá dejaría la publicación en revisión con
            // el canal ya resuelto. El bloqueo de la fila y el estado NeedsReview impiden que otra resolución la cierre dos veces.
            var resolved = await unitOfWork.ExecuteInTransactionAsync(
                ct => ResolveCoreAsync(request.FormId, request.PublicationId, published, userId, ct),
                CommitPolicy.OnSuccess,
                cancellationToken);
            if (resolved.IsFailure) return resolved.Error;

            LogPublicationResolved(logger, request.FormId, request.PublicationId, published);
            var refreshed = await reader.FindPublicationAsync(request.FormId, request.PublicationId, cancellationToken)
                ?? throw new InvalidOperationException("The form publication disappeared after resolving it.");
            return await details.BuildPublicationAsync(refreshed, cancellationToken);
        });
    }

    public Task<Result<FormPublicationResponse>> DiscardAsync(Guid formId, Guid publicationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPublicationResponse>(logger, clock, "DiscardFormPublication", async () =>
        {
            if (currentUser.UserId is not { } userId || userId == Guid.Empty) return AccessErrors.Wrong;
            if (!await reader.ExistsAsync(formId, cancellationToken)) return FormDefinitionErrors.NotFound;

            var discarded = await unitOfWork.ExecuteInTransactionAsync(
                ct => DiscardCoreAsync(formId, publicationId, userId, ct),
                CommitPolicy.OnSuccess,
                cancellationToken);
            if (discarded.IsFailure) return discarded.Error;

            LogPublicationDiscarded(logger, formId, publicationId);
            var refreshed = await reader.FindPublicationAsync(formId, publicationId, cancellationToken)
                ?? throw new InvalidOperationException("The form publication disappeared after discarding it.");
            return await details.BuildPublicationAsync(refreshed, cancellationToken);
        });

    public Task<Result<FormPublicationExecution?>> ClaimAsync(Guid publicationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPublicationExecution?>(logger, clock, "ClaimFormPublication", () =>
            unitOfWork.ExecuteInTransactionAsync(ct => ClaimCoreAsync(publicationId, ct), CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result<DateTime?>> RenewLeaseAsync(Guid publicationId, DateTime leaseExpiresAtUtc, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<DateTime?>(logger, clock, "RenewFormPublicationLease", () =>
            unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    var renewed = await repository.RenewWorkAsync(publicationId, leaseExpiresAtUtc, nowUtc, ct);
                    if (renewed is { } expiresAtUtc)
                    {
                        await versionCreator.ScheduleLeaseGuardAsync(publicationId, expiresAtUtc - nowUtc, ct);
                    }

                    return Result.Success(renewed);
                },
                CommitPolicy.OnSuccess,
                cancellationToken));

    public Task<Result<bool>> CompleteAsync(Guid publicationId, DateTime leaseExpiresAtUtc, StructuredPublicationResult outcome,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return OperationLog.RunAsync<bool>(logger, clock, "CompleteFormPublication", () =>
            unitOfWork.ExecuteInTransactionAsync(ct => ApplyChannelOutcomeCoreAsync(publicationId, leaseExpiresAtUtc, outcome, ct),
                CommitPolicy.OnSuccess, cancellationToken));
    }

    public Task<Result> RecoverAsync(Guid publicationId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecoverFormPublication", () =>
            unitOfWork.ExecuteInTransactionAsync(ct => RecoverCoreAsync(publicationId, ct), CommitPolicy.OnSuccess, cancellationToken));

    private async Task<Result<FormPublicationAcceptedResponse>> CreateCoreAsync(CreateFormPublicationRequest request, CancellationToken ct)
    {
        var state = await repository.LockStateAsync(request.FormId, ct);
        if (state is null) return FormDefinitionErrors.NotFound;

        // Publicar uno dado de baja lo reactiva, y solo vale si quien publica lo sabe (revisión de la E17): una baja o una reactivación
        // de otro desde el chequeo, que no cambia el xmin del borrador (T7), es un conflicto. Va primero, bajo la fila de estado: las
        // demás reglas se calcularían sobre un estado que la pantalla no vio, y al recargar el chequeo nuevo las vuelve a decir.
        if ((request.Reactivate == true) != state.IsDeactivated)
            throw new ConcurrencyConflictException("The form was deactivated or reactivated since its publication was checked.");

        var definition = await repository.GetDefinitionSnapshotAsync(request.FormId, ct);
        if (definition is null) return FormDefinitionErrors.NotFound;

        var draft = definition.ReadDraft();
        await versionCreator.LockDraftCatalogsAsync(draft, ct);

        var currentHash = definition.ComputeContentHash();
        if (!string.Equals(currentHash, request.ContentHash!.Trim(), StringComparison.Ordinal))
            return FormPublicationErrors.DraftChanged;

        if (await repository.FindOpenIdAsync(request.FormId, ct) is { } openId)
            return FormPublicationErrors.InProgress(openId);

        var activeVersion = state.ActiveVersionId is { } activeId
            ? await repository.GetVersionAsync(request.FormId, activeId, ct)
            : null;
        var lastVersionNumber = await repository.GetLastVersionNumberAsync(request.FormId, ct);
        var nextVersionNumber = lastVersionNumber + 1;

        var hasConnectedNumber = channel.IsAvailable && await channel.HasConnectedNumberAsync(ct);
        var appOnly = draft.AppOnly || !hasConnectedNumber;
        var draftCheck = await publicationPolicy.CheckDraftAsync(definition.Id, definition.Name, definition.Prefix, draft,
            nextVersionNumber, activeVersion?.ReadQuestions(), ct, appOnly);
        if (draftCheck.Failure is not null) return draftCheck.Failure;

        if (!hasConnectedNumber && draft.Audience == FormAudience.Customers)
            return FormPublicationErrors.ChannelUnavailable;

        if (!state.IsDeactivated
            && activeVersion is not null
            && activeVersion.AppOnly == appOnly
            && string.Equals(activeVersion.ContentHash, currentHash, StringComparison.Ordinal)
            && (appOnly || !await channel.HasAccountWithoutFlowAsync(activeVersion.Id, ct)))
        {
            return FormPublicationErrors.NothingToPublish;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var created = await versionCreator.CreateAsync(definition, state, nextVersionNumber, nowUtc, ct, publishWithoutNumber: !hasConnectedNumber);
        if (created.IsFailure) return created.Error;

        repository.AddVersion(created.Value.Version);
        repository.Add(created.Value.Publication);
        if (created.Value.Work is { } work)
        {
            repository.AddWork(work);
            await versionCreator.EnqueuePublicationAsync(created.Value.Publication.Id, ct);
        }
        else
        {
            // La activación en la aplicación no pasa por el worker que avisa del reemplazo.
            await channel.ScheduleRetirementCheckAsync(request.FormId, ct);
        }
        versionCreator.StageNotice(created.Value.Publication.Id);

        return new FormPublicationAcceptedResponse(created.Value.Publication.Id, created.Value.Publication.State);
    }

    private async Task<Result<FormPublicationExecution?>> ClaimCoreAsync(Guid publicationId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var claimed = await ClaimOpenPublicationAsync(publicationId, nowUtc, ct);
        if (claimed is null) return Result.Success<FormPublicationExecution?>(null);

        var (work, publication) = claimed.Value;
        if (publication.State == FormPublicationState.NeedsReview)
        {
            work.Complete();
            return Result.Success<FormPublicationExecution?>(null);
        }

        var resuming = publication.State == FormPublicationState.Preparing;
        var canPublish = (publication.State == FormPublicationState.Accepted || resuming)
            && await publicationPolicy.CanStillPublishAsync(currentUser.UserId, ct);
        if (publication.State == FormPublicationState.Accepted)
        {
            // Si quien publicó perdió forms.publish antes de tocar Meta, la publicación termina Failed (§6.4).
            if (!canPublish)
            {
                await FailBeforePublicationAsync(publication, work, nowUtc, ct);
                LogPublicationFailedWithoutPermission(logger, publication.DefinitionId, publication.Id);
                return Result.Success<FormPublicationExecution?>(null);
            }

            var begun = publication.BeginPreparing();
            if (begun.IsFailure) return begun.Error;
            versionCreator.StageNotice(publication.Id);
        }

        // Al retomar Preparing, otra copia pudo iniciar el envío. Sin permiso solo se consulta el resultado.
        if (canPublish)
        {
            var definition = await repository.GetDefinitionSnapshotAsync(publication.DefinitionId, ct);
            var version = await repository.GetVersionAsync(publication.DefinitionId, publication.VersionId, ct);
            if (definition is null || version is null)
            {
                // Al retomar una preparación, otra copia ya pudo haber enviado un Flow.
                if (resuming) await channel.StageDiscardAsync(publicationId, ct);
                await FailBeforePublicationAsync(publication, work, nowUtc, ct);
                return Result.Success<FormPublicationExecution?>(null);
            }

            await versionCreator.ScheduleLeaseGuardAsync(work.Id, work.LeaseExpiresAtUtc!.Value - nowUtc, ct);
            return Result.Success<FormPublicationExecution?>(new FormPublicationExecution(publication.Id, IsCheckOnly: false,
                FormStructuredVersionBuilder.ToStructuredVersion(version, definition.Prefix), work.LeaseExpiresAtUtc!.Value));
        }

        await versionCreator.ScheduleLeaseGuardAsync(work.Id, work.LeaseExpiresAtUtc!.Value - nowUtc, ct);
        return Result.Success<FormPublicationExecution?>(
            new FormPublicationExecution(publication.Id, IsCheckOnly: true, Version: null, work.LeaseExpiresAtUtc!.Value));
    }

    /// <summary>
    /// Aplica lo que respondió el canal. Desde el worker trae su reclamo (<paramref name="claimLeaseExpiresAtUtc"/>) y, si otra copia
    /// la retomó mientras tanto, devuelve <c>false</c> sin tocar nada; «Consultar» de una persona no reclama y pasa <c>null</c>.
    /// </summary>
    private async Task<Result<bool>> ApplyChannelOutcomeCoreAsync(Guid publicationId, DateTime? claimLeaseExpiresAtUtc,
        StructuredPublicationResult outcome, CancellationToken ct)
    {
        var formId = await repository.FindFormIdByPublicationIdAsync(publicationId, ct);
        if (formId is null) return FormPublicationErrors.NotFound;

        var state = await repository.LockStateAsync(formId.Value, ct);
        var publication = await repository.GetByIdAsync(formId.Value, publicationId, ct);
        var work = await repository.GetWorkForUpdateAsync(publicationId, ct);
        if (state is null || publication is null) return FormPublicationErrors.NotFound;

        // Si mientras el worker consultaba una persona descartó o resolvió la publicación, se respeta su cierre terminal (§6.4).
        if (!publication.IsOpen)
        {
            if (publication.State == FormPublicationState.Published) work?.Complete();
            else work?.Fail();
            return true;
        }

        // Con la fila del trabajo bloqueada: si el lease venció y otra copia la retomó, el resultado atrasado de esta no pisa el de
        // aquella (por ejemplo, dejar Failed un Flow que la otra publicó). La que la tiene ahora la cierra.
        if (claimLeaseExpiresAtUtc is { } claimed && work?.IsHeldBy(claimed) != true) return false;

        // «Consultar» de una persona mientras una copia la tiene con el lease vigente no toca nada: reprogramar el trabajo le quitaría
        // el reclamo, su heartbeat cortaría la llamada al canal y la próxima copia solo verificaría, sin subir ni publicar lo que
        // faltaba. La cierra esa copia.
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (claimLeaseExpiresAtUtc is null && work?.IsLeasedAt(nowUtc) == true) return true;

        publication.SetFlowName(outcome.FlowName);
        versionCreator.StageNotice(publication.Id);

        switch (outcome.State)
        {
            case StructuredPublicationState.Published:
                {
                    var activated = await versionCreator.ActivateAsync(state, () => publication.PublishAndActivate(state, nowUtc), ct);
                    if (activated.IsFailure) return activated.Error;
                    work?.Complete();
                    await channel.ScheduleRetirementCheckAsync(formId.Value, ct);
                    LogPublicationPublished(logger, publication.DefinitionId, publication.Id);
                    return true;
                }

            case StructuredPublicationState.Pending:
                {
                    if (publication.State == FormPublicationState.NeedsReview) return true;
                    var pending = publication.MarkPublishing();
                    if (pending.IsFailure) return pending.Error;
                    await versionCreator.ScheduleNextCheckAsync(work, nowUtc, outcome.NextCheckAtUtc, ct);
                    return true;
                }

            case StructuredPublicationState.Uncertain when outcome.RequiresReview:
                {
                    var review = publication.RequireReview(outcome.ErrorCode);
                    if (review.IsFailure) return review.Error;
                    work?.Complete();
                    return true;
                }

            case StructuredPublicationState.Uncertain:
                {
                    if (publication.State == FormPublicationState.NeedsReview) return true;
                    var unconfirmed = publication.MarkUnconfirmed(outcome.ErrorCode);
                    if (unconfirmed.IsFailure) return unconfirmed.Error;
                    await versionCreator.ScheduleNextCheckAsync(work, nowUtc, outcome.NextCheckAtUtc, ct);
                    return true;
                }

            default:
                {
                    var failed = publication.Fail(outcome.ErrorCode, FormDetailBuilder.SerializeIssues(outcome.Issues), nowUtc);
                    if (failed.IsFailure) return failed.Error;
                    // El rechazo de una cuenta cierra la versión completa, incluso si otra quedó sin confirmar.
                    await channel.StageDiscardAsync(publicationId, ct);
                    work?.Fail();
                    versionCreator.StageBellNotice(publication.Id);
                    await channel.ScheduleRetirementCheckAsync(formId.Value, ct);
                    LogPublicationFailed(logger, publication.DefinitionId, publication.Id, outcome.ErrorCode ?? "none");
                    return true;
                }
        }
    }

    private async Task<Result> ResolveCoreAsync(Guid formId, Guid publicationId, bool published, Guid userId, CancellationToken ct)
    {
        var state = await repository.LockStateAsync(formId, ct);
        if (state is null) return FormDefinitionErrors.NotFound;

        var publication = await repository.GetByIdAsync(formId, publicationId, ct);
        if (publication is null) return FormPublicationErrors.NotFound;

        var work = await repository.GetWorkForUpdateAsync(publicationId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var resolved = await versionCreator.ActivateAsync(state, () => publication.Resolve(published, state, userId, nowUtc), ct);
        if (resolved.IsFailure) return resolved;
        versionCreator.StageNotice(publication.Id);

        if (published) work?.Complete();
        else
        {
            work?.Fail();
            versionCreator.StageBellNotice(publication.Id);
        }
        await channel.ScheduleRetirementCheckAsync(formId, ct);
        return Result.Success();
    }

    private async Task<Result> DiscardCoreAsync(Guid formId, Guid publicationId, Guid userId, CancellationToken ct)
    {
        var state = await repository.LockStateAsync(formId, ct);
        if (state is null) return FormDefinitionErrors.NotFound;

        var publication = await repository.GetByIdAsync(formId, publicationId, ct);
        if (publication is null) return FormPublicationErrors.NotFound;

        var work = await repository.GetWorkForUpdateAsync(publicationId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var discarded = publication.Discard(userId, nowUtc);
        if (discarded.IsFailure) return discarded;
        await channel.StageDiscardAsync(publicationId, ct);
        versionCreator.StageNotice(publication.Id);
        versionCreator.StageBellNotice(publication.Id);

        work?.Fail();
        await channel.ScheduleRetirementCheckAsync(formId, ct);
        return Result.Success();
    }

    private async Task FailBeforePublicationAsync(FormPublication publication, FormPublicationWork work, DateTime nowUtc, CancellationToken ct)
    {
        publication.Fail(null, null, nowUtc);
        work.Fail();
        versionCreator.StageNotice(publication.Id);
        versionCreator.StageBellNotice(publication.Id);
        // La publicación abierta también suspendía el retiro de versiones anteriores.
        await channel.ScheduleRetirementCheckAsync(publication.DefinitionId, ct);
    }

    private async Task<Result> RecoverCoreAsync(Guid publicationId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var claimed = await ClaimOpenPublicationAsync(publicationId, nowUtc, ct);
        if (claimed is null) return Result.Success();

        var (work, publication) = claimed.Value;
        if (publication.State == FormPublicationState.Accepted)
        {
            await FailBeforePublicationAsync(publication, work, nowUtc, ct);
            LogPublicationFailedWithoutPermission(logger, publication.DefinitionId, publication.Id);
            return Result.Success();
        }

        if (publication.State != FormPublicationState.NeedsReview)
        {
            var review = publication.RequireReview(publication.ErrorCode);
            if (review.IsFailure) return review;
            versionCreator.StageNotice(publication.Id);
        }

        work.Complete();
        return Result.Success();
    }

    /// <summary>
    /// Toma los bloqueos en el mismo orden que las personas (concurrencia.md): primero la fila de estado del formulario y después la
    /// del trabajo. Al revés, «Consultar», «Descartar» o «Salió/No salió» se trababan con el worker y PostgreSQL cortaba una de las dos.
    /// </summary>
    private async Task<(FormPublicationWork Work, FormPublication Publication)?> ClaimOpenPublicationAsync(Guid publicationId,
        DateTime nowUtc, CancellationToken ct)
    {
        var formId = await repository.FindFormIdByPublicationIdAsync(publicationId, ct);
        var state = formId is { } id ? await repository.LockStateAsync(id, ct) : null;

        var work = await repository.ClaimWorkAsync(publicationId, nowUtc, ct);
        if (work is null) return null;
        if (formId is null)
        {
            work.Fail();
            return null;
        }

        var publication = await repository.GetByIdAsync(formId.Value, publicationId, ct);
        if (state is null || publication is null)
        {
            work.Fail();
            return null;
        }

        if (!publication.IsOpen)
        {
            if (publication.State == FormPublicationState.Published) work.Complete();
            else work.Fail();
            return null;
        }

        return (work, publication);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Form {FormId} publication {PublicationId} accepted.")]
    private static partial void LogPublicationAccepted(ILogger logger, Guid formId, Guid publicationId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form {FormId} publication {PublicationId} published.")]
    private static partial void LogPublicationPublished(ILogger logger, Guid formId, Guid publicationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form {FormId} publication {PublicationId} failed: {ErrorCode}.")]
    private static partial void LogPublicationFailed(ILogger logger, Guid formId, Guid publicationId, string errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form {FormId} publication {PublicationId} failed because publisher lost permission before touching channel.")]
    private static partial void LogPublicationFailedWithoutPermission(ILogger logger, Guid formId, Guid publicationId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form {FormId} publication {PublicationId} resolved manually (published: {Published}).")]
    private static partial void LogPublicationResolved(ILogger logger, Guid formId, Guid publicationId, bool published);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form {FormId} publication {PublicationId} discarded.")]
    private static partial void LogPublicationDiscarded(ILogger logger, Guid formId, Guid publicationId);
}
