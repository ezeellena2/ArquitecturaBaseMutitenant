using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Comprueba quién guardó los datos en la ficha de la persona y cuándo. La pantalla admite corregir la propuesta.
/// Una primera carga exige que la fila creada siga intacta.
/// </summary>
internal sealed class FormPersonDataWriteGuard(IFormPersonDataRepository repository) : IAssistantActionWriteGuard
{
    public string ActionKey => FormPersonDataActionSource.ValuesId + "@1";

    public async Task<bool> CheckAsync(Guid targetId, uint? baseVersion, uint version, Guid ownerUserId, DateTime proposedAtUtc,
        IReadOnlyList<AssistantActionReference> references, CancellationToken ct)
    {
        Guid[] data = [.. references.Where(item => item.Kind == "personData").Select(item => item.Id)];
        if (data.Length == 0 || version == 0 || version == baseVersion) return false;
        await repository.LockForValuesAsync(data, targetId, ct);
        await repository.LockSourcesAsync([.. references.Where(item => item.Kind == "catalog").Select(item => item.Id)], ct);
        var row = await repository.LockValuesAsync(targetId, ct);
        if (row is null || row.MemberId != targetId || row.Version != version) return false;

        var proposed = StoredInstant.Truncate(proposedAtUtc);
        return baseVersion is null
            ? row.ModifiedAtUtc is null && row.ModifiedBy is null && row.CreatedBy == ownerUserId
                && StoredInstant.Truncate(row.CreatedAtUtc) > proposed
            : row.ModifiedBy == ownerUserId && row.ModifiedAtUtc is { } changed && StoredInstant.Truncate(changed) > proposed;
    }
}
