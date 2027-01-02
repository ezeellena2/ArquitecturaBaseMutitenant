using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Asignación de pertenencia entre carpetas, formularios y catálogos (E26, B4). Usa revisión determinística por elemento para
/// evitar falsos 409 contra el editor del borrador (T7) y avanza la versión de las carpetas que cambiaron y de la que las contiene,
/// para detectar conflictos cruzados con <c>PUT /folders/{id}/forms</c> y con quien iba a borrarlas. En catálogos respeta el orden
/// acíclico con decisión 320.
/// </summary>
internal sealed partial class FormFolderAssignmentService(
    IFormFolderRepository repository,
    IFormDefinitionRepository definitions,
    IFormFolderReader reader,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IAuditLog auditLog,
    ILiveNoticeOutbox liveNotices,
    IDurableIdempotencyWriter idempotency,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormFolderAssignmentService> logger) : IFormFolderAssignmentService
{
    public Task<Result<VersionResponse>> UpdateFolderFormsAsync(UpdateFormFolderFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdateFormFolderForms", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var saved = await unitOfWork.ExecuteInTransactionAsync(inner => UpdateFolderFormsCoreAsync(request, inner),
                CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;

            LogFolderFormsUpdated(logger, request.FolderId);
            return VersionResponse.Of(saved);
        });
    }

    public Task<Result<FormAssignedFoldersResponse>> GetFormFoldersAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormAssignedFoldersResponse>(logger, clock, "GetFormAssignedFolders", async () =>
        {
            var folderIds = await reader.ListFolderIdsForFormAsync(formId, ct);
            return folderIds is null
                ? FormDefinitionErrors.NotFound
                : FormAssignedFoldersResponse.Of(folderIds);
        });

    public Task<Result<FormAssignedFoldersResponse>> UpdateFormFoldersAsync(UpdateAssignedFoldersRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormAssignedFoldersResponse>(logger, clock, "UpdateFormAssignedFolders", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var saved = await unitOfWork.ExecuteInTransactionAsync(inner => UpdateFormFoldersCoreAsync(request, inner),
                CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;

            LogFormFoldersUpdated(logger, request.TargetId);
            return saved.Value;
        });
    }

    public Task<Result<FormAssignedFoldersResponse>> GetCatalogFoldersAsync(Guid catalogId, CancellationToken ct) =>
        OperationLog.RunAsync<FormAssignedFoldersResponse>(logger, clock, "GetCatalogAssignedFolders", async () =>
        {
            var folderIds = await reader.ListFolderIdsForCatalogAsync(catalogId, ct);
            return folderIds is null
                ? FormCatalogErrors.NotFound
                : FormAssignedFoldersResponse.Of(folderIds);
        });

    public Task<Result<FormAssignedFoldersResponse>> UpdateCatalogFoldersAsync(UpdateAssignedFoldersRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormAssignedFoldersResponse>(logger, clock, "UpdateCatalogAssignedFolders", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var saved = await unitOfWork.ExecuteInTransactionAsync(inner => UpdateCatalogFoldersCoreAsync(request, inner),
                CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;

            LogCatalogFoldersUpdated(logger, request.TargetId);
            return saved.Value;
        });
    }

    private async Task<Result<FormFolder>> UpdateFolderFormsCoreAsync(UpdateFormFolderFormsRequest request, CancellationToken ct)
    {
        Guid[] addIds = request.AddFormIds is { Count: > 0 } ? [.. request.AddFormIds.Distinct()] : [];
        var addSet = addIds.ToHashSet();
        Guid[] removeIds = request.RemoveFormIds is { Count: > 0 }
            ? [.. request.RemoveFormIds.Distinct().Where(id => !addSet.Contains(id))]
            : [];

        if (addIds.Length > 0)
        {
            if (addIds.Any(id => id == Guid.Empty)) return FormDefinitionErrors.NotFound;
            var existingForms = await repository.LockExistingFormIdsAsync(addIds, ct);
            if (existingForms.Count != addIds.Length) return FormDefinitionErrors.NotFoundAmong(addIds.Except(existingForms));
        }

        var folders = await repository.LockFoldersAsync([request.FolderId], ct);
        if (!folders.TryGetValue(request.FolderId, out var folder)) return FormFolderErrors.NotFound;
        if (folder.Version != request.Version!.Value)
            throw new ConcurrencyConflictException("The form folder changed since it was read.");

        // Solo los vínculos de los formularios del pedido: una carpeta puede tener miles.
        var links = await repository.ListFormLinksInFolderAsync(folder.Id, [.. addIds, .. removeIds], ct);
        var linkedIds = links.Select(link => link.FormId).ToHashSet();
        Guid[] toAdd = [.. addIds.Where(id => !linkedIds.Contains(id))];
        FormFolderForm[] toRemove = [.. links.Where(link => !addSet.Contains(link.FormId))];
        idempotency.BindReceipt(FormEditReceipts.FolderForms, folder.Id);
        if (toAdd.Length == 0 && toRemove.Length == 0) return folder;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var actorId = currentUser.UserId;
        foreach (var formId in toAdd) repository.AddFormLink(FormFolderForm.Create(folder.Id, formId, nowUtc, actorId));
        repository.RemoveFormLinks(toRemove);

        foreach (var changed in folders.Values) repository.MarkUpdated(changed);
        auditLog.RecordForms(folder.Id, toAdd, [.. toRemove.Select(link => link.FormId)]);
        StageLiveNotice(folder.Id);
        return folder;
    }

    private async Task<Result<FormAssignedFoldersResponse>> UpdateFormFoldersCoreAsync(UpdateAssignedFoldersRequest request, CancellationToken ct)
    {
        // Dos personas que eligen carpetas distintas para un formulario que no está en ninguna no tienen otra fila en común: con el
        // bloqueo compartido no se esperarían, y quedaría en las dos.
        if (await definitions.LockStateAsync(request.TargetId, ct) is null) return FormDefinitionErrors.NotFound;
        var existingForms = await repository.LockExistingFormIdsAsync([request.TargetId], ct);
        if (existingForms.Count == 0) return FormDefinitionErrors.NotFound;

        var prepared = await PrepareElementFoldersAsync(
            request,
            () => repository.ListFolderIdsForFormAsync(request.TargetId, ct),
            ct);
        if (prepared.IsFailure) return prepared.Error;

        var (desiredIds, toAdd, toRemoveIds, changedFolders) = prepared.Value;
        if (toAdd.Length > 0 || toRemoveIds.Length > 0)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var actorId = currentUser.UserId;
            var currentLinks = await repository.ListFormLinksForFormAsync(request.TargetId, ct);
            var removeSet = toRemoveIds.ToHashSet();
            repository.RemoveFormLinks(currentLinks.Where(link => removeSet.Contains(link.FolderId)));
            foreach (var folderId in toAdd) repository.AddFormLink(FormFolderForm.Create(folderId, request.TargetId, nowUtc, actorId));

            foreach (var folder in changedFolders) repository.MarkUpdated(folder);
            auditLog.RecordFolders(nameof(FormDefinition), request.TargetId, toAdd, toRemoveIds);
            StageLiveNotice(request.TargetId);
        }

        idempotency.BindReceipt(FormEditReceipts.FormFolders, request.TargetId);
        return FormAssignedFoldersResponse.Of(desiredIds);
    }

    private async Task<Result<FormAssignedFoldersResponse>> UpdateCatalogFoldersCoreAsync(UpdateAssignedFoldersRequest request, CancellationToken ct)
    {
        if (!await repository.LockCatalogForShareAsync(request.TargetId, ct)) return FormCatalogErrors.NotFound;

        var prepared = await PrepareElementFoldersAsync(
            request,
            () => repository.ListFolderIdsForCatalogAsync(request.TargetId, ct),
            ct);
        if (prepared.IsFailure) return prepared.Error;

        var (desiredIds, toAdd, toRemoveIds, changedFolders) = prepared.Value;
        if (toAdd.Length > 0 || toRemoveIds.Length > 0)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var actorId = currentUser.UserId;
            var currentLinks = await repository.ListCatalogLinksForCatalogAsync(request.TargetId, ct);
            var removeSet = toRemoveIds.ToHashSet();
            repository.RemoveCatalogLinks(currentLinks.Where(link => removeSet.Contains(link.FolderId)));
            foreach (var folderId in toAdd) repository.AddCatalogLink(FormFolderCatalog.Create(folderId, request.TargetId, nowUtc, actorId));

            foreach (var folder in changedFolders) repository.MarkUpdated(folder);
            auditLog.RecordFolders(nameof(FormCatalog), request.TargetId, toAdd, toRemoveIds);
            StageLiveNotice(request.TargetId);
        }

        idempotency.BindReceipt(FormEditReceipts.CatalogFolders, request.TargetId);
        return FormAssignedFoldersResponse.Of(desiredIds);
    }

    private async Task<Result<PreparedFolderChange>> PrepareElementFoldersAsync(
        UpdateAssignedFoldersRequest request, Func<Task<IReadOnlyList<Guid>>> loadCurrentIds, CancellationToken ct)
    {
        Guid[] desiredIds = [.. request.FolderIds!.Distinct().Order()];
        if (desiredIds.Any(id => id == Guid.Empty)) return FormFolderErrors.NotFound;

        var beforeLockIds = await loadCurrentIds();
        var folders = await repository.LockFoldersAsync([.. beforeLockIds, .. desiredIds], ct);

        var currentIds = await loadCurrentIds();
        var currentRevision = FormFolderMembershipRevision.Compute(currentIds);
        if (!string.Equals(currentRevision, request.Revision, StringComparison.Ordinal))
            return RequestErrors.ConcurrencyConflict;
        if (desiredIds.Any(id => !folders.ContainsKey(id))) return FormFolderErrors.NotFound;

        var currentSet = currentIds.ToHashSet();
        var desiredSet = desiredIds.ToHashSet();
        Guid[] toAdd = [.. desiredIds.Where(id => !currentSet.Contains(id))];
        Guid[] toRemove = [.. currentIds.Where(id => !desiredSet.Contains(id))];
        FormFolder[] changed = [.. toAdd.Concat(toRemove).Select(id => folders[id])];
        var parents = changed.Select(folder => folder.ParentFolderId).OfType<Guid>().Select(id => folders[id]);

        return new PreparedFolderChange(desiredIds, toAdd, toRemove, [.. changed.Union(parents)]);
    }

    private void StageLiveNotice(Guid resourceId) =>
        liveNotices.Add(LiveNoticeAddress.Tenant(tenantContext.RequiredTenantId), new LiveNotice(LiveNoticeKind.Forms, resourceId));

    /// <summary>Lo que entra y lo que sale, con las carpetas que cambiaron y la que contiene a cada una.</summary>
    private sealed record PreparedFolderChange(Guid[] DesiredIds, Guid[] ToAdd, Guid[] ToRemove, FormFolder[] ChangedFolders);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form folder {FolderId} forms assignment updated.")]
    private static partial void LogFolderFormsUpdated(ILogger logger, Guid folderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form {FormId} folder assignments updated.")]
    private static partial void LogFormFoldersUpdated(ILogger logger, Guid formId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form catalog {CatalogId} folder assignments updated.")]
    private static partial void LogCatalogFoldersUpdated(ILogger logger, Guid catalogId);
}
