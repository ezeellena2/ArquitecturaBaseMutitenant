using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Diseño de formularios de la organización (E14, B3): listado, resumen, detalle, alta con prefijo propuesto y edición del borrador con
/// concurrencia optimista (<c>xmin</c>) aislada del estado operativo (<see cref="FormDefinitionState"/>).
/// </summary>
internal sealed partial class FormDefinitionService(
    IFormReader reader,
    IFormDefinitionRepository repository,
    FormPrefixResolver prefixResolver,
    FormDraftEditor draftEditor,
    FormDetailBuilder details,
    FormPreviewBuilder previewBuilder,
    IFormMetaCallQuotaService metaCallQuota,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    IPermissionService permissions,
    ICurrentUser user,
    TimeProvider clock,
    ILogger<FormDefinitionService> logger) : IFormDefinitionService
{
    public Task<Result<PagedResult<FormSummaryResponse>>> ListAsync(ListFormsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormSummaryResponse>>(logger, clock, "ListForms", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await CanReadRecordsAsync(cancellationToken)) return await reader.ListAsync(request, cancellationToken);

            // Sin formrecords.read la lista sigue como en la E14 (79): sin la cantidad ni la última respuesta, y un orden por respuestas
            // vuelve al de siempre, como «Lo usan» en los catálogos, para que el orden tampoco deje ver los conteos.
            var effective = FormListSortFields.IsRecordSort(SortDescriptor.Parse(request.Sort)) ? request with { Sort = null } : request;
            var page = await reader.ListAsync(effective, cancellationToken);
            return page.Map(form => form with { RecordCount = null, LastRecord = null });
        });
    }

    public Task<Result<PagedResult<FormOverviewResponse>>> ListOverviewAsync(ListFormOverviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormOverviewResponse>>(logger, clock, "ListFormOverview", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await reader.ListOverviewAsync(request, cancellationToken);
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

            Result<(FormDefinition Definition, FormDetailBuilder.CreatedDetailContext Context)> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync(ct => CreateCoreAsync(request, ct), CommitPolicy.OnSuccess,
                    cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPrefix)
            {
                return FormDefinitionErrors.PrefixTaken;
            }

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

            Result<(FormDefinition Definition, FormDraft Draft)> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync(ct => UpdateDraftCoreAsync(request, ct), CommitPolicy.OnSuccess,
                    cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPrefix)
            {
                return FormDefinitionErrors.PrefixTaken;
            }

            if (saved.IsFailure) return saved.Error;
            var (definition, draft) = saved.Value;
            LogFormDraftSaved(logger, definition.Id);

            return new FormDraftUpdatedResponse(
                definition.Version,
                FormDraftEditor.ToQuestionResponses(draft.Questions),
                FormDraftEditor.ToTitleResponses(draft.Titles));
        });
    }

    public Task<Result<FormPreviewLinkResponse>> GetPreviewAsync(Guid formId, Guid versionId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormPreviewLinkResponse>(logger, clock, "GetFormPreview", async () =>
        {
            var version = await previewBuilder.LoadPublishedVersionAsync(formId, versionId, cancellationToken);
            if (version.IsFailure) return version.Error;

            var admitted = await metaCallQuota.AdmitAsync(cancellationToken);
            if (admitted.IsFailure) return admitted.Error;

            return await previewBuilder.RequestPreviewAsync(version.Value, cancellationToken);
        });

    private async Task<Result<(FormDefinition Definition, FormDetailBuilder.CreatedDetailContext Context)>> CreateCoreAsync(
        CreateFormRequest request, CancellationToken ct)
    {
        await draftEditor.LockCatalogsAsync(request.Questions, ct);
        await repository.LockPrefixAsync(ct);
        var catalogsCheck = await draftEditor.ValidateCatalogsAsync(request.Questions, currentDraft: null, ct);
        if (catalogsCheck.IsFailure) return catalogsCheck.Error;
        var prefix = await prefixResolver.ResolveForCreateAsync(request.Name, request.Prefix, ct);
        if (prefix.IsFailure) return prefix.Error;
        var created = draftEditor.Create(request, prefix.Value);
        if (created.IsFailure) return created.Error;
        var context = await details.PrepareCreatedContextAsync(ct);
        return (created.Value, context);
    }

    private async Task<Result<(FormDefinition Definition, FormDraft Draft)>> UpdateDraftCoreAsync(
        UpdateFormDraftRequest request, CancellationToken ct)
    {
        // Primero el estado (como al publicar y al capturar), después catálogos y prefijo: una primera publicación que fija el
        // prefijo espera a este guardado o este guardado la ve fijada.
        var state = await repository.LockStateAsync(request.FormId, ct);
        await draftEditor.LockCatalogsAsync(request.Questions, ct);
        await repository.LockPrefixAsync(ct);
        var definition = await repository.GetByIdAsync(request.FormId, request.Version!.Value, ct);
        if (definition is null) return FormDefinitionErrors.NotFound;
        if (definition.Version != request.Version.Value)
            throw new ConcurrencyConflictException("The form draft changed since it was read.");

        var isPrefixLocked = state?.IsPrefixLocked == true;
        var publishedFieldIds = await reader.ListPublishedFieldIdsAsync(request.FormId, ct);

        var prefixCheck = await prefixResolver.ValidateChangeAsync(definition, request.Prefix, isPrefixLocked, ct);
        if (prefixCheck.IsFailure) return prefixCheck.Error;

        var catalogsCheck = await draftEditor.ValidateCatalogsAsync(request.Questions, definition.ReadDraft(), ct);
        if (catalogsCheck.IsFailure) return catalogsCheck.Error;

        var saved = draftEditor.Save(definition, request, isPrefixLocked, publishedFieldIds);
        if (saved.IsFailure) return saved.Error;

        return (definition, saved.Value);
    }

    private Task<bool> CanReadRecordsAsync(CancellationToken ct) => user.UserId is { } me
        ? permissions.HasPermissionAsync(me, Permissions.Forms.RecordsRead, ct)
        : Task.FromResult(false);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} created.")]
    private static partial void LogFormCreated(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form definition {FormId} draft saved.")]
    private static partial void LogFormDraftSaved(ILogger logger, Guid formId);
}
