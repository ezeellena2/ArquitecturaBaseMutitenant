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
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Administración de carpetas de formularios y catálogos (`forms.manage`, E26). Bloquea siempre en orden acíclico
/// (FormDefinitionStates → organización de carpetas → FormFolders ordenados por Id) y emite aviso en vivo sin payload.
/// La versión de una raíz avanza también con lo que cambia adentro: quien confirma su borrado con un aviso viejo recibe 409.
/// </summary>
internal sealed partial class FormFolderService(
    IFormFolderRepository repository,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IAuditLog auditLog,
    ILiveNoticeOutbox liveNotices,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormFolderService> logger,
    IDurableIdempotencyWriter? idempotency = null) : IFormFolderService
{
    public Task<Result<FormFolderCreatedResponse>> CreateAsync(CreateFormFolderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormFolderCreatedResponse>(logger, clock, "CreateFormFolder", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.Icon is not null && !FormIcon.IsValid(request.Icon)) return FormFolderErrors.IconInvalid;

            var saved = await SaveHandlingUniqueNameAsync(inner => CreateCoreAsync(request, inner), ct);
            if (saved.IsFailure) return saved.Error;

            var folder = saved.Value;
            LogFolderCreated(logger, folder.Id);
            return new FormFolderCreatedResponse(folder.Id, folder.ParentFolderId, folder.Name, folder.ShownIcon, folder.SystemKey, folder.Version);
        });
    }

    public Task<Result<VersionResponse>> UpdateAsync(UpdateFormFolderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdateFormFolder", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.ReplaceIcon && request.Icon is not null && !FormIcon.IsValid(request.Icon)) return FormFolderErrors.IconInvalid;

            var saved = await SaveHandlingUniqueNameAsync(inner => UpdateCoreAsync(request, inner), ct);
            if (saved.IsFailure) return saved.Error;

            LogFolderUpdated(logger, saved.Value.Id);
            return new VersionResponse(saved.Value.Version);
        });
    }

    public Task<Result<VersionResponse>> MoveAsync(MoveFormFolderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, clock, "MoveFormFolder", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.ReplaceIcon && request.Icon is not null && !FormIcon.IsValid(request.Icon)) return FormFolderErrors.IconInvalid;

            var saved = await SaveHandlingUniqueNameAsync(inner => MoveCoreAsync(request, inner), ct);
            if (saved.IsFailure) return saved.Error;

            LogFolderMoved(logger, saved.Value.Id);
            return new VersionResponse(saved.Value.Version);
        });
    }

    public Task<Result> DeleteAsync(DeleteFormFolderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "DeleteFormFolder", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var deleted = await unitOfWork.ExecuteInTransactionAsync(inner => DeleteCoreAsync(request, inner), CommitPolicy.OnSuccess, ct);
            if (deleted.IsFailure) return deleted;

            LogFolderDeleted(logger, request.FolderId);
            return Result.Success();
        });
    }

    private async Task<Result<FormFolder>> CreateCoreAsync(CreateFormFolderRequest request, CancellationToken ct)
    {
        Guid[] formIds = request.FormIds is { Count: > 0 } ? [.. request.FormIds.Distinct()] : [];
        if (formIds.Length > 0)
        {
            if (formIds.Any(id => id == Guid.Empty)) return FormDefinitionErrors.NotFound;
            var existingForms = await repository.LockExistingFormIdsAsync(formIds, ct);
            if (existingForms.Count != formIds.Length) return FormDefinitionErrors.NotFoundAmong(formIds.Except(existingForms));
        }

        await repository.LockOrganizationAsync(ct);
        FormFolder? parent = null;
        if (request.ParentFolderId is { } parentId)
        {
            var locked = await repository.LockFoldersAsync([parentId], ct);
            if (!locked.TryGetValue(parentId, out parent)) return FormFolderErrors.NotFound;
            if (!parent.IsRoot) return FormFolderErrors.MaxDepthExceeded;
        }

        if (await repository.CountAsync(ct) >= FormFolder.MaxPerOrganization) return FormFolderErrors.LimitReached;

        var cleanName = request.Name!.Trim();
        if (await repository.ExistsNameInParentAsync(request.ParentFolderId, FormFolder.NormalizeName(cleanName), null, ct))
            return FormFolderErrors.NameTaken;

        var created = FormFolder.Create(request.ParentFolderId, cleanName, request.Icon);
        if (created.IsFailure) return created.Error;

        var folder = created.Value;
        repository.Add(folder);
        if (parent is not null) repository.MarkUpdated(parent);
        idempotency?.BindReceipt(FormFolderWriteReceipts.ReferenceKind, folder.Id);
        if (formIds.Length > 0)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var actorId = currentUser.UserId;
            foreach (var formId in formIds) repository.AddFormLink(FormFolderForm.Create(folder.Id, formId, nowUtc, actorId));
            auditLog.RecordForms(folder.Id, formIds, []);
        }

        StageLiveNotice(folder.Id);
        return folder;
    }

    private async Task<Result<FormFolder>> UpdateCoreAsync(UpdateFormFolderRequest request, CancellationToken ct)
    {
        // Quien crea la carpeta de una plantilla también mira si el nombre está libre: sin la organización bloqueada, los dos lo tomarían.
        await repository.LockOrganizationAsync(ct);
        var folders = await repository.LockFoldersAsync([request.FolderId], ct);
        if (!folders.TryGetValue(request.FolderId, out var folder)) return FormFolderErrors.NotFound;
        if (folder.Version != request.Version!.Value)
            throw new ConcurrencyConflictException("The form folder changed since it was read.");

        var cleanName = request.Name!.Trim();
        if (await repository.ExistsNameInParentAsync(folder.ParentFolderId, FormFolder.NormalizeName(cleanName), folder.Id, ct))
            return FormFolderErrors.NameTaken;

        var updated = folder.Update(cleanName, request.Icon, request.ReplaceIcon);
        if (updated.IsFailure) return updated.Error;

        repository.MarkUpdated(folder);
        idempotency?.BindReceipt(FormEditReceipts.Folder, folder.Id);
        StageLiveNotice(folder.Id);
        return folder;
    }

    private async Task<Result<FormFolder>> MoveCoreAsync(MoveFormFolderRequest request, CancellationToken ct)
    {
        await repository.LockOrganizationAsync(ct);
        Guid[] toLock = request.ParentFolderId is { } targetId ? [request.FolderId, targetId] : [request.FolderId];
        var folders = await repository.LockFoldersAsync(toLock, ct);

        if (!folders.TryGetValue(request.FolderId, out var folder)) return FormFolderErrors.NotFound;
        if (folder.Version != request.Version!.Value)
            throw new ConcurrencyConflictException("The form folder changed since it was read.");
        if (folder.SystemKey is not null) return FormFolderErrors.SystemProtected;
        if (request.ParentFolderId == folder.Id) return FormFolderErrors.CannotMoveIntoSelf;

        if (request.ParentFolderId is { } parentId)
        {
            if (!folders.TryGetValue(parentId, out var parent)) return FormFolderErrors.NotFound;
            if (!parent.IsRoot) return FormFolderErrors.MaxDepthExceeded;
            if (await repository.HasSubfoldersAsync(folder.Id, ct)) return FormFolderErrors.HasSubfolders;
        }

        if (await repository.ExistsNameInParentAsync(request.ParentFolderId, folder.NameNormalized, folder.Id, ct))
            return FormFolderErrors.NameTaken;

        var previousParentId = folder.ParentFolderId;
        var moved = folder.MoveTo(request.ParentFolderId, request.Icon, request.ReplaceIcon);
        if (moved.IsFailure) return moved.Error;

        repository.MarkUpdated(folder);
        if (previousParentId != folder.ParentFolderId)
        {
            // Cambió lo que tienen adentro las dos: la que la perdió y la que la recibe.
            if (previousParentId is { } left) repository.MarkUpdated(folders[left]);
            if (folder.ParentFolderId is { } entered) repository.MarkUpdated(folders[entered]);
        }

        idempotency?.BindReceipt(FormEditReceipts.Move, folder.Id);
        StageLiveNotice(folder.Id);
        return folder;
    }

    private async Task<Result> DeleteCoreAsync(DeleteFormFolderRequest request, CancellationToken ct)
    {
        await repository.LockOrganizationAsync(ct);
        var subfolderIds = await repository.ListSubfolderIdsAsync(request.FolderId, ct);
        var folders = await repository.LockFoldersAsync([request.FolderId, .. subfolderIds], ct);

        if (!folders.TryGetValue(request.FolderId, out var folder)) return FormFolderErrors.NotFound;
        if (folder.Version != request.Version!.Value)
            throw new ConcurrencyConflictException("The form folder changed since it was read.");
        if (folder.SystemKey is not null) return FormFolderErrors.SystemProtected;

        // Los vínculos los borra la cascada de la base: leerlos y borrarlos de a uno tendría frenada a la organización con miles.
        foreach (var subfolderId in subfolderIds) repository.Remove(folders[subfolderId]);
        repository.Remove(folder);
        if (folder.ParentFolderId is { } parentId) repository.MarkUpdated(folders[parentId]);

        StageLiveNotice(folder.Id);
        return Result.Success();
    }

    private async Task<Result<FormFolder>> SaveHandlingUniqueNameAsync(
        Func<CancellationToken, Task<Result<FormFolder>>> work, CancellationToken ct)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(work, CommitPolicy.OnSuccess, ct);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormFolderName)
        {
            return FormFolderErrors.NameTaken;
        }
    }

    private void StageLiveNotice(Guid folderId) =>
        liveNotices.Add(LiveNoticeAddress.Tenant(tenantContext.RequiredTenantId), new LiveNotice(LiveNoticeKind.Forms, folderId));

    [LoggerMessage(Level = LogLevel.Information, Message = "Form folder {FolderId} created.")]
    private static partial void LogFolderCreated(ILogger logger, Guid folderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form folder {FolderId} updated.")]
    private static partial void LogFolderUpdated(ILogger logger, Guid folderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form folder {FolderId} moved.")]
    private static partial void LogFolderMoved(ILogger logger, Guid folderId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Form folder {FolderId} deleted.")]
    private static partial void LogFolderDeleted(ILogger logger, Guid folderId);
}
