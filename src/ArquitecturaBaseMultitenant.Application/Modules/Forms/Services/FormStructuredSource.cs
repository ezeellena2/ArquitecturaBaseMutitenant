using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Expone al canal de atención los formularios con versión activa para un destinatario y resuelve su oferta dinámica (E14, §6.6, §6b.2 y §7):
/// con <c>forms</c> apagada informa <c>false</c>; a un empleado le exige cuenta activa y <c>formrecords.create</c>; al operador le entrega
/// únicamente conteos y problemas, nunca los nombres de las opciones. La lista y la búsqueda por id pasan por el filtro de
/// disponibilidad (E17, B2, <see cref="FormAvailabilityPolicy"/>), que el reader aplica en SQL: un dado de baja o un borrado no se
/// ofrecen ni se mandan, y un envío abierto se sigue respondiendo.
/// </summary>
internal sealed class FormStructuredSource(
    IFeatureService features,
    IFormReader forms,
    FormOfferBuilder offers,
    IPermissionService permissions,
    IUserStatusReader users,
    IAccountCultureReader cultures) : IStructuredFormSource
{
    private const string FeatureKey = "forms";

    private static readonly IReadOnlyCollection<FormAudience> MemberAudiences = [FormAudience.Employees, FormAudience.Both];
    private static readonly IReadOnlyCollection<FormAudience> ContactAudiences = [FormAudience.Customers, FormAudience.Both];

    public Task<bool> IsAvailableAsync(CancellationToken ct) => features.IsEnabledAsync(FeatureKey, ct);

    public async Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(page);
        if (!await CanRecipientAnswerAsync(recipient, ct))
        {
            return PagedResult.Empty<StructuredFormChoice>(page);
        }

        var activePage = await forms.ListActiveVersionsForAudienceAsync(AudiencesFor(recipient.Kind), page, ct);
        if (activePage.Items.Count == 0)
        {
            return activePage.WithItems<StructuredFormChoice>([]);
        }

        var cultureName = recipient.UserId is { } userId ? await cultures.FindByUserIdAsync(userId, ct) : null;
        StructuredFormVersion[] versions = [.. activePage.Items.Select(FormStructuredVersionBuilder.ToStructuredVersion)];
        var built = await offers.BuildManyAsync(versions, recipient, cultureName, ct);
        StructuredFormChoice[] choices =
        [
            .. activePage.Items.Select((row, index) => new StructuredFormChoice(
                row.DefinitionId,
                row.VersionId,
                row.Number,
                row.Name,
                row.Prefix,
                versions[index].Questions.Count,
                built[index].OptionCounts,
                built[index].Problems)),
        ];

        return activePage.WithItems<StructuredFormChoice>(choices);
    }

    public async Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        if (!await CanRecipientAnswerAsync(recipient, ct))
        {
            return null;
        }

        var row = await forms.FindActiveVersionForAudienceAsync(definitionId, versionId, AudiencesFor(recipient.Kind), ct);
        if (row is null)
        {
            return null;
        }

        var version = FormStructuredVersionBuilder.ToStructuredVersion(row);
        var cultureName = recipient.UserId is { } userId ? await cultures.FindByUserIdAsync(userId, ct) : null;
        var built = await offers.BuildAsync(version, recipient, cultureName, ct);
        return built.ToSendableForm(version);
    }

    /// <summary>Contrato de la E17 (K1): hasta que B7 lea las versiones que ya no se usan, ninguna está retirada.</summary>
    public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        return Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private async Task<bool> CanRecipientAnswerAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        if (!await IsAvailableAsync(ct)) return false;
        return recipient.Kind switch
        {
            StructuredRecipientKind.Member => recipient.UserId is { } userId
                && userId != Guid.Empty
                && await users.GetStatusAsync(userId, ct) == UserStatus.Active
                && await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct),
            StructuredRecipientKind.Contact => recipient.ContactId is { } contactId && contactId != Guid.Empty,
            _ => false,
        };
    }

    private static IReadOnlyCollection<FormAudience> AudiencesFor(StructuredRecipientKind kind) =>
        kind == StructuredRecipientKind.Member ? MemberAudiences : ContactAudiences;
}
