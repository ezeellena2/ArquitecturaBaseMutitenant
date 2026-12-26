using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Resuelve el destino de carpeta al proponer y copiar una plantilla de biblioteca (E26, B5): carpeta del sistema por
/// <c>systemKey</c> para estándares o carpeta opcional elegida por quien copia.
/// </summary>
internal sealed class FormTemplateFolderWriter(
    IFormFolderRepository repository,
    IFormFolderReader reader,
    ITenantContext tenantContext,
    IAuditLog auditLog,
    ILiveNoticeOutbox liveNotices,
    TimeProvider clock)
{
    public async Task<FormTemplateUseProposalResponse> EnrichProposalAsync(
        FormTemplateUseProposalResponse proposal, string? systemFolderKey, CancellationToken ct)
    {
        if (systemFolderKey is null) return proposal;

        var existing = await reader.FindBySystemKeyAsync(systemFolderKey, ct);
        var (defaultName, defaultIcon) = ResolveSystemFolderDefaults(systemFolderKey);
        var systemFolder = existing is not null
            ? new FormTemplateSystemFolderResponse(systemFolderKey, existing.Id, existing.Name, existing.Icon)
            : new FormTemplateSystemFolderResponse(systemFolderKey, null, defaultName, defaultIcon);

        return proposal with { SystemFolder = systemFolder };
    }

    /// <summary>Guarda la copia en su carpeta, dentro de la transacción que la crea. Sin clave ni carpeta elegida no hace nada.</summary>
    public async Task<Result> AttachCopiedFormAsync(
        Guid formId, string? systemFolderKey, Guid? requestedFolderId, Guid actorId, CancellationToken ct)
    {
        Result<FormFolder> destination;
        if (systemFolderKey is not null) destination = await EnsureSystemFolderAsync(systemFolderKey, ct);
        else if (requestedFolderId is { } folderId) destination = await LockRequestedFolderAsync(folderId, ct);
        else return Result.Success();
        if (destination.IsFailure) return destination.Error;

        var folder = destination.Value;
        if (requestedFolderId is { } requested && requested != folder.Id) return FormFolderErrors.SystemDestinationRequired;

        repository.AddFormLink(FormFolderForm.Create(folder.Id, formId, clock.GetUtcNow().UtcDateTime, actorId));
        auditLog.RecordFolders(nameof(FormDefinition), formId, [folder.Id], []);
        liveNotices.Add(LiveNoticeAddress.Tenant(tenantContext.RequiredTenantId), new LiveNotice(LiveNoticeKind.Forms, folder.Id));
        return Result.Success();
    }

    private async Task<Result<FormFolder>> LockRequestedFolderAsync(Guid folderId, CancellationToken ct)
    {
        var folders = await repository.LockFoldersAsync([folderId], ct);
        if (!folders.TryGetValue(folderId, out var folder)) return FormFolderErrors.NotFound;

        foreach (var changed in folders.Values) repository.MarkUpdated(changed);
        return folder;
    }

    private async Task<Result<FormFolder>> EnsureSystemFolderAsync(string systemKey, CancellationToken ct)
    {
        await repository.LockOrganizationAsync(ct);
        if (await repository.FindBySystemKeyAsync(systemKey, ct) is { } existing)
        {
            repository.MarkUpdated(existing);
            return existing;
        }

        var (name, icon) = ResolveSystemFolderDefaults(systemKey);
        if (await repository.FindRootByNormalizedNameAsync(FormFolder.NormalizeName(name), ct) is { } sameName)
        {
            // Una carpeta del sistema se puede renombrar, así que el nombre puede ser el de otra.
            if (sameName.SystemKey is not null) return FormFolderErrors.NameTakenOn("folderId");
            sameName.AssignSystemKey(systemKey);
            repository.MarkUpdated(sameName);
            return sameName;
        }

        if (await repository.CountAsync(ct) >= FormFolder.MaxPerOrganization) return FormFolderErrors.LimitReached;

        var created = FormFolder.Create(parentFolderId: null, name, icon, systemKey);
        if (created.IsFailure) return created.Error;

        repository.Add(created.Value);
        return created.Value;
    }

    private static (string Name, string Icon) ResolveSystemFolderDefaults(string systemKey) => systemKey switch
    {
        "arca" => ("ARCA", "\U0001F3DB\uFE0F"),
        _ => (char.ToUpperInvariant(systemKey[0]) + systemKey[1..], FormIcon.Folder),
    };
}
