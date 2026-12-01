using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// La página de personas de las herramientas que listan gente (usuarios, integrantes de una empresa o de un rol, cuentas de
/// Plataforma): hasta <see cref="AssistantTechnicalLimits.QuickRows"/> filas con su estado, el total y si hay más, y la copia
/// del nombre de cada persona con cuenta, que la instantánea borra si esa cuenta pide la baja. Cada herramienta conserva su
/// lector, su permiso y su alcance.
/// </summary>
internal static class AssistantPeopleToolPage
{
    internal static Result<AssistantToolData> From<T>(Result<PagedResult<T>> result, Func<T, AssistantPersonRowResponse> person,
        Func<T, Guid?> accountId)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(accountId);
        if (result.IsFailure) return result.Error;
        var rows = result.Value.Items.Take(AssistantTechnicalLimits.QuickRows).Select(row => (Person: person(row), AccountId: accountId(row))).ToArray();
        return new AssistantQuickToolData(new AssistantPeopleQuickDataResponse([.. rows.Select(row => row.Person)], result.Value.TotalCount, result.Value.HasNext))
        {
            SubjectCopies = [.. rows.Where(row => row.AccountId != null && row.Person.DisplayName != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.AccountId!.Value, AssistantSnapshotCopyKind.PeopleDisplayName, row.Person.Id))],
            SubjectLabels = [.. rows.Where(row => row.AccountId != null && !string.IsNullOrWhiteSpace(row.Person.DisplayName)).Select(row =>
                new Domain.Assistant.AssistantSubjectLabel(row.AccountId!.Value, row.Person.DisplayName!))],
        };
    }
}
