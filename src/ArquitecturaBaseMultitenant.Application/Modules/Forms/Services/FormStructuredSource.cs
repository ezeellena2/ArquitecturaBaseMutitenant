using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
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
internal sealed partial class FormStructuredSource(
    IFeatureService features,
    IFormReader forms,
    FormOfferBuilder offers,
    IPermissionService permissions,
    IUserStatusReader users,
    IAccountCultureReader cultures,
    FormStructuredResendPolicy resend,
    FormIconAvailability? icons = null) : IStructuredFormSource
{
    private const string FeatureKey = "forms";

    // Más formularios que estos no se comparan: sin verlos todos no se puede asegurar que el nombre sea de uno solo.
    private const int MaxAppOnlyNames = 1000;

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
        StructuredFormVersion[] versions =
            [.. activePage.Items.Where(row => !row.AppOnly).Select(FormStructuredVersionBuilder.ToStructuredVersion)];
        var built = await offers.BuildManyAsync(versions, recipient, cultureName, ct);
        var offered = versions.Select((version, index) => new StructuredFormChoice(version.DefinitionId, version.VersionId,
            version.Number, version.Name, version.Prefix, version.Questions.Count, built[index].OptionCounts, built[index].Problems))
            .ToDictionary(choice => choice.VersionId);
        StructuredFormChoice[] choices = [.. activePage.Items.Select(row => row.AppOnly
            ? new StructuredFormChoice(row.DefinitionId, row.VersionId, row.Number, row.Name, row.Prefix, 0, [], [],
                AppOnly: true, PublishedWithoutNumber: row.PublishedWithoutNumber)
            : offered[row.VersionId])];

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

        return await FindActiveSendableAsync(recipient, definitionId, versionId, ct);
    }

    public async Task<StructuredSendableForm?> FindSendableByVersionAsync(StructuredRecipient recipient, Guid versionId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        if (!await resend.CanRecipientAnswerAsync(recipient, ct))
        {
            return null;
        }

        var sendable = await FindActiveSendableAsync(recipient, null, versionId, ct);
        return sendable?.Version.AppOnly == true ? null : sendable;
    }

    public async Task<StructuredAppOnlyForm?> FindAppOnlyAsync(StructuredRecipient recipient, string requestedName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        // Un cliente no entra a la app de la organización: el enlace no le sirve.
        if (recipient.Kind != StructuredRecipientKind.Member || !await CanRecipientAnswerAsync(recipient, ct)) return null;

        var names = await forms.ListAppOnlyNamesAsync(MemberAudiences, formId: null, MaxAppOnlyNames + 1, ct);
        return names.Count <= MaxAppOnlyNames && FormAppOnlyMatchPolicy.Find(requestedName, names) is { } match
            ? new StructuredAppOnlyForm(match.DefinitionId, match.Name)
            : null;
    }

    public async Task<bool> CanLoadAppOnlyAsync(StructuredRecipient recipient, Guid definitionId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        return recipient.Kind == StructuredRecipientKind.Member && await resend.CanRecipientAnswerAsync(recipient, ct)
            && (await forms.ListAppOnlyNamesAsync(MemberAudiences, definitionId, 1, ct)).Count == 1;
    }

    private async Task<StructuredSendableForm?> FindActiveSendableAsync(StructuredRecipient recipient, Guid? definitionId,
        Guid versionId, CancellationToken ct)
    {
        var row = await forms.FindActiveVersionForAudienceAsync(definitionId, versionId, AudiencesFor(recipient.Kind), ct);
        if (row is null)
        {
            return null;
        }

        var version = FormStructuredVersionBuilder.ToStructuredVersion(row);
        if (row.AppOnly)
            return new StructuredSendableForm(version, new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), [])
            { OfferWhen = row.OfferWhen };

        var cultureName = recipient.UserId is { } userId ? await cultures.FindByUserIdAsync(userId, ct) : null;
        var built = await offers.BuildAsync(version, recipient, cultureName, ct);
        return built.ToSendableForm(version) with
        {
            OfferWhen = row.OfferWhen,
            Icon = icons?.InWhatsApp == true ? row.Icon : null,
        };
    }

    /// <summary>
    /// Las versiones que ya no se usan (E17, B7), para que el canal retire sus Flows: en uso queda solo la activa de un formulario
    /// disponible (<see cref="FormAvailabilityPolicy"/>), así que salen las reemplazadas, las de una publicación <c>Failed</c> y todas
    /// las de uno dado de baja o borrado. Una publicación abierta suspende la respuesta de todo su formulario: si falla, la activa
    /// sigue en uso, y si sale, la anterior pasa a reemplazada en la próxima consulta. Un id ajeno o inexistente no está retirado. No
    /// mira la funcionalidad <c>forms</c>: apagarla no vuelve a usar ninguna versión.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0) return [];

        var usages = await forms.ListVersionUsagesAsync(versionIds, ct);
        return [.. usages.Where(IsRetired).Select(usage => usage.VersionId)];
    }

    public async Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct)
    {
        // La página avanza por todas las versiones: si se cortara por las retiradas, la activa podría esconder las que siguen.
        var usages = await forms.ListVersionUsagesAsync(definitionId, after, limit, ct);
        return new StructuredRetiredVersions([.. usages.Where(IsRetired).Select(usage => usage.VersionId)],
            usages.Count == limit ? usages[^1].VersionId : null);
    }

    private static bool IsRetired(FormVersionUsageRow usage) =>
        !usage.HasOpenPublication
        && (usage.IsDeleted
            || !FormAvailabilityPolicy.IsAvailable(usage.ActiveVersionId, usage.DeactivatedAtUtc)
            || usage.ActiveVersionId != usage.VersionId);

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
