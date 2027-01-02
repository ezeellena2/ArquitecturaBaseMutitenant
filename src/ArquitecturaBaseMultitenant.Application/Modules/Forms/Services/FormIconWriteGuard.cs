using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Verifica bajo el bloqueo del formulario que la versión recibida fue escrita por el titular después de la propuesta.</summary>
internal sealed class FormIconWriteGuard(IFormDefinitionRepository repository, IFormReader forms) : IAssistantActionWriteGuard
{
    public string ActionKey => FormIconActionSource.FormId + "@1";

    public async Task<bool> CheckAsync(Guid targetId, uint? baseVersion, uint version, Guid ownerUserId, DateTime proposedAtUtc,
        IReadOnlyList<AssistantActionReference> references, CancellationToken ct)
    {
        if (baseVersion is null || version == 0 || version == baseVersion) return false;
        var state = await repository.LockStateAsync(targetId, ct);
        if (state is null || state.DefinitionId != targetId || state.IsDeactivated) return false;
        var row = await forms.FindAsync(targetId, ct);
        return row is { DeactivatedAtUtc: null } && row.Id == targetId && row.Version == version
            && row.ModifiedBy == ownerUserId && StoredInstant.Truncate(row.ModifiedAtUtc) > StoredInstant.Truncate(proposedAtUtc);
    }
}

/// <summary>El catálogo debe seguir activo y la edición confirmada pertenecer a quien recibió la propuesta.</summary>
internal sealed class CatalogIconWriteGuard(IFormCatalogRepository repository, IFormCatalogReader catalogs) : IAssistantActionWriteGuard
{
    public string ActionKey => FormIconActionSource.CatalogId + "@1";

    public async Task<bool> CheckAsync(Guid targetId, uint? baseVersion, uint version, Guid ownerUserId, DateTime proposedAtUtc,
        IReadOnlyList<AssistantActionReference> references, CancellationToken ct)
    {
        if (baseVersion is null || version == 0 || version == baseVersion) return false;
        await repository.LockAsync([targetId], ct);
        var row = await catalogs.FindAsync(targetId, ct);
        return row is { IsActive: true, IsPendingProposal: false } && row.Id == targetId && row.Version == version
            && row.ModifiedBy == ownerUserId && StoredInstant.Truncate(row.ModifiedAtUtc) > StoredInstant.Truncate(proposedAtUtc);
    }
}
