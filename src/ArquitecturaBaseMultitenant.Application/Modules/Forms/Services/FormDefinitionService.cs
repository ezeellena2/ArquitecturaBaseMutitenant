using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Diseño de formularios de la organización (E14, B3): listado, resumen, detalle, alta con prefijo propuesto y edición del borrador con
/// concurrencia optimista (<c>xmin</c>) aislada del estado operativo (<see cref="FormDefinitionState"/>), y su ciclo de vida: dar de
/// baja, borrar y copiar (E17).
/// </summary>
internal sealed partial class FormDefinitionService(
    IFormReader reader,
    IFormDefinitionRepository repository,
    FormDraftEditor draftEditor,
    FormDetailBuilder details,
    FormPreviewBuilder previewBuilder,
    FormListBuilder lists,
    FormLifecycleWriter lifecycle,
    FormDefinitionCopyCreator copies,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormDefinitionService> logger) : IFormDefinitionService
{
    public Task<Result<PagedResult<FormSummaryResponse>>> ListAsync(ListFormsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormSummaryResponse>>(logger, clock, "ListForms", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await lists.BuildAsync(request, cancellationToken);
        });
    }

    public Task<Result<PagedResult<FormOverviewResponse>>> ListOverviewAsync(ListFormOverviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormOverviewResponse>>(logger, clock, "ListFormOverview", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await lists.BuildOverviewAsync(request, cancellationToken);
        });
    }

    public Task<Result<FormFilterCountsResponse>> GetFilterCountsAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "GetFormFilterCounts",
            async () => Result.Success(await reader.CountFiltersAsync(cancellationToken)));

    public Task<Result<FormDetailResponse>> GetAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormDetailResponse>(logger, clock, "GetForm", async () =>
        {
            var stored = await reader.FindAsync(formId, cancellationToken);
            if (stored is null) return FormDefinitionErrors.NotFound;
            return await details.BuildAsync(stored, cancellationToken);
        });

    public Task<Result<FormDetailResponse>> CreateAsync(CreateFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormDetailResponse>(logger, clock, "CreateForm", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (FormDraftEditor.CheckBeforeCreate(request) is { } invalidDraft) return invalidDraft;

            var saved = await SaveClaimingPrefixAsync(ct => CreateCoreAsync(request, ct), cancellationToken);
            if (saved.IsFailure) return saved.Error;
            var (definition, context) = saved.Value;
            LogFormCreated(logger, definition.Id);

            // La versión y el detalle salen de la entidad insertada y del contexto leído adentro de la transacción (concurrencia.md, idempotencia.md).
            return FormDetailBuilder.BuildCreated(definition, context, clock.GetUtcNow().UtcDateTime);
        });
    }

    public Task<Result<FormDraftUpdatedResponse>> UpdateDraftAsync(UpdateFormDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormDraftUpdatedResponse>(logger, clock, "UpdateFormDraft", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (FormDraftEditor.CheckBeforeUpdate(request) is { } invalidDraft) return invalidDraft;

            var saved = await SaveClaimingPrefixAsync(ct => UpdateDraftCoreAsync(request, ct), cancellationToken);
            if (saved.IsFailure) return saved.Error;
            var (definition, draft, filters) = saved.Value;
            LogFormDraftSaved(logger, definition.Id);

            return new FormDraftUpdatedResponse(
                definition.Version,
                FormDraftEditor.ToQuestionResponses(draft.Questions, filters),
                FormDraftEditor.ToTitleResponses(draft.Titles), draft.AppOnly);
        });
    }

    public Task<Result<FormPreviewLinkResponse>> GetPreviewAsync(Guid formId, Guid versionId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPreviewLinkResponse>(logger, clock, "GetFormPreview", async () =>
        {
            var version = await previewBuilder.LoadPublishedVersionAsync(formId, versionId, cancellationToken);
            if (version.IsFailure) return version.Error;
            return await previewBuilder.RequestPreviewAsync(version.Value, cancellationToken);
        });

    public Task<Result<FormDeactivationResponse>> DeactivateAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormDeactivationResponse>(logger, clock, "DeactivateForm", async () =>
        {
            // Una sola UoW, bajo el bloqueo de la fila de estado (E17, T7): no escribe la del borrador ni le cambia el xmin a quien edita.
            var deactivated = await unitOfWork.ExecuteInTransactionAsync(ct => lifecycle.DeactivateAsync(formId, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (deactivated.IsFailure) return deactivated.Error;

            LogFormDeactivated(logger, formId);
            return deactivated.Value;
        });

    public Task<Result<FormLifecycleResponse>> GetLifecycleAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormLifecycleResponse>(logger, clock, "GetFormLifecycle", async () =>
        {
            // Sin transacción: el canal se lee fuera de toda UoW, y uno borrado no se encuentra.
            var stored = await reader.FindAsync(formId, cancellationToken);
            if (stored is null) return FormDefinitionErrors.NotFound;
            return await details.BuildLifecycleAsync(stored, cancellationToken);
        });

    public Task<Result> DeleteAsync(DeleteFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "DeleteForm", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;

            // Lo del canal se lee antes y fuera de la UoW; lo de Forms se comprueba bajo el bloqueo de la fila de estado.
            var openSends = await lifecycle.CheckNoOpenSendsAsync(request.FormId, cancellationToken);
            if (openSends.IsFailure) return openSends;

            var deleted = await unitOfWork.ExecuteInTransactionAsync(ct => lifecycle.DeleteAsync(request.FormId, request.Version!.Value, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            if (deleted.IsFailure) return deleted;

            LogFormDeleted(logger, request.FormId);
            return Result.Success();
        });
    }

    public Task<Result<FormCopyProposalResponse>> ProposeCopyAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ProposeFormCopy", () => copies.ProposeAsync(formId, cancellationToken));

    public Task<Result<FormDetailResponse>> CopyAsync(CopyFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormDetailResponse>(logger, clock, "CopyForm", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (!FormDefinition.IsValidPrefix(request.Prefix)) return FormDefinitionErrors.PrefixInvalid;

            var saved = await SaveClaimingPrefixAsync(ct => CopyCoreAsync(request, ct), cancellationToken);
            if (saved.IsFailure) return saved.Error;
            var (definition, context) = saved.Value;
            LogFormCopied(logger, request.FormId, definition.Id);
            return FormDetailBuilder.BuildCreated(definition, context, clock.GetUtcNow().UtcDateTime);
        });
    }

    // Alta, copia y borrador en una UoW cada uno: el choque del índice único del prefijo (dos a la vez con el mismo) es PrefixTaken.
    private async Task<Result<T>> SaveClaimingPrefixAsync<T>(Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(work, CommitPolicy.OnSuccess, cancellationToken);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPrefix)
        {
            return FormDefinitionErrors.PrefixTaken;
        }
    }

    private async Task<Result<(FormDefinition Definition, FormDetailBuilder.CreatedDetailContext Context)>> CopyCoreAsync(
        CopyFormRequest request, CancellationToken ct)
    {
        var copied = await copies.CopyAsync(request, ct);
        if (copied.IsFailure) return copied.Error;
        return (copied.Value, await details.PrepareCreatedContextAsync(copied.Value, ct));
    }

    private async Task<Result<(FormDefinition Definition, FormDetailBuilder.CreatedDetailContext Context)>> CreateCoreAsync(
        CreateFormRequest request, CancellationToken ct)
    {
        await draftEditor.LockReferencesAsync(request.Questions, ct);
        await repository.LockPrefixAsync(ct);
        var catalogsCheck = await draftEditor.ValidateCatalogsAsync(request.Questions, currentDraft: null, ct);
        if (catalogsCheck.IsFailure) return catalogsCheck.Error;
        var filters = await draftEditor.DecideRecipientFiltersAsync(request.Questions, request.Audience!.Value, currentDraft: null, ct);
        if (filters.IsFailure) return filters.Error;
        var created = await draftEditor.CreateAsync(request, filters.Value, ct);
        if (created.IsFailure) return created.Error;
        var context = await details.PrepareCreatedContextAsync(created.Value, ct);
        return (created.Value, context);
    }

    private async Task<Result<(FormDefinition Definition, FormDraft Draft,
        IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>> Filters)>> UpdateDraftCoreAsync(
        UpdateFormDraftRequest request, CancellationToken ct)
    {
        // Primero el estado (como al publicar y al capturar), después los datos de los filtros, los catálogos y el prefijo: una
        // primera publicación que fija el prefijo espera a este guardado o este guardado la ve fijada.
        var state = await repository.LockStateAsync(request.FormId, ct);
        await draftEditor.LockReferencesAsync(request.Questions, ct);
        await repository.LockPrefixAsync(ct);
        var definition = await repository.GetByIdAsync(request.FormId, request.Version!.Value, ct);
        if (definition is null) return FormDefinitionErrors.NotFound;
        if (definition.Version != request.Version.Value)
            throw new ConcurrencyConflictException("The form draft changed since it was read.");

        var isPrefixLocked = state?.IsPrefixLocked == true;
        var publishedFieldIds = await reader.ListPublishedFieldIdsAsync(request.FormId, ct);

        var prefixCheck = await draftEditor.ValidatePrefixChangeAsync(definition, request.Prefix, isPrefixLocked, ct);
        if (prefixCheck.IsFailure) return prefixCheck.Error;

        var currentDraft = definition.ReadDraft();
        var catalogsCheck = await draftEditor.ValidateCatalogsAsync(request.Questions, currentDraft, ct);
        if (catalogsCheck.IsFailure) return catalogsCheck.Error;
        var filters = await draftEditor.DecideRecipientFiltersAsync(request.Questions, request.Audience!.Value, currentDraft, ct);
        if (filters.IsFailure) return filters.Error;

        var previousName = definition.Name;
        var saved = await draftEditor.SaveAsync(definition, request, isPrefixLocked, publishedFieldIds, filters.Value, ct);
        if (saved.IsFailure) return saved.Error;
        if (!string.Equals(previousName, definition.Name, StringComparison.Ordinal))
            lifecycle.StageBellNotice(definition.Id);

        // Los nombres de los filtros salen de lo que se leyó con los catálogos bloqueados, como el resto de la respuesta.
        var described = await details.DescribeRecipientFiltersAsync(saved.Value.Questions, ct);
        return (definition, saved.Value, described);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} created.")]
    private static partial void LogFormCreated(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} draft saved.")]
    private static partial void LogFormDraftSaved(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} deactivated.")]
    private static partial void LogFormDeactivated(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} deleted.")]
    private static partial void LogFormDeleted(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} copied as {CopyId}.")]
    private static partial void LogFormCopied(ILogger logger, Guid formId, Guid copyId);
}
