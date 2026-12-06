using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// La persona de la organización que una acción del asistente tiene como destino (ADR 0068 §5), para todas las fuentes: la de
/// Usuarios y la pestaña «Datos» de Formularios (E16). Se busca por su nombre o su correo con la búsqueda del listado de Usuarios,
/// de a una página, y la de una propuesta guardada se lee por id. Con varias parecidas vuelve con <see cref="MemberErrors.AmbiguousCode"/>.
/// También dice cómo se ve en la tarjeta (su nombre y el correo que la distingue) y qué cuenta nombra la propuesta.
/// </summary>
internal sealed class MemberActionResolver(IOrganizationUserReader users, TimeProvider timeProvider)
{
    /// <summary>Igual por su nombre o su correo gana; si no hay, una sola parecida por su nombre.</summary>
    internal async Task<Result<OrganizationUserRow>> MatchAsync(string? text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return MemberErrors.NotFound;
        var trimmed = text.Trim();
        var page = await users.ListAsync(new ListOrganizationUsersRequest
        {
            Search = AssistantActionInputs.SearchOf(trimmed),
            PageSize = AssistantActionLimits.Candidates,
        }, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        var exact = page.Items.Where(row => AssistantActionInputs.Same(row.DisplayName, trimmed)
            || (row.Email is { } email && string.Equals(email.Value, trimmed, StringComparison.OrdinalIgnoreCase))).ToArray();
        var candidates = exact.Length > 0 ? exact : page.Items.Where(row => AssistantActionInputs.Contains(row.DisplayName, trimmed)).ToArray();
        return candidates.Length switch
        {
            1 => candidates[0],
            0 => MemberErrors.NotFound,
            // Con varias personas parecidas no se elige una: el modelo pregunta a quién.
            _ => MemberErrors.Ambiguous,
        };
    }

    /// <summary>La persona de una propuesta guardada, por su id; <c>null</c> si ya no está en la organización.</summary>
    internal async Task<OrganizationUserRow?> FindAsync(Guid? memberId, CancellationToken cancellationToken) =>
        memberId is { } id ? await users.FindByIdAsync(id, timeProvider.GetUtcNow().UtcDateTime, cancellationToken) : null;

    /// <summary>El destino como lo muestra la tarjeta, con la versión de lo que cambia la acción.</summary>
    internal static AssistantActionTargetView TargetOf(OrganizationUserRow row, uint version) =>
        new(row.MemberId, Label(row), version, Detail(row));

    /// <summary>
    /// La cuenta de la persona destino (no su membresía) y los nombres con que la nombra la propuesta: si esa cuenta se da de baja,
    /// la propuesta queda «ya no disponible». Una invitación sin cuenta no nombra a nadie.
    /// </summary>
    internal static AssistantActionResolution WithSubject(AssistantActionResolution resolution, OrganizationUserRow? target) =>
        target?.UserId is { } userId
            ? resolution with
            {
                SubjectUserIds = [userId],
                SubjectLabels = [.. new[] { target.DisplayName, target.Email?.DisplayValue }
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => new AssistantActionSubjectLabel(userId, value!))],
            }
            : resolution;

    private static string Label(OrganizationUserRow row) =>
        row.DisplayName.Length > 0 ? row.DisplayName : row.Email?.DisplayValue ?? row.Phone?.Value ?? string.Empty;

    // Con nombre, el correo la distingue de otra con el mismo nombre; sin nombre, el correo ya es su nombre.
    private static string? Detail(OrganizationUserRow row) => row.DisplayName.Length > 0 ? row.Email?.DisplayValue : null;
}
