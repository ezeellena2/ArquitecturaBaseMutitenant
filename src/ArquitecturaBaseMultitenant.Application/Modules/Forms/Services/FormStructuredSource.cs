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
/// únicamente conteos y problemas, nunca los nombres de las opciones.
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
        var choices = new List<StructuredFormChoice>(activePage.Items.Count);
        foreach (var row in activePage.Items)
        {
            var version = FormVersionCreator.ToStructuredVersion(row);
            var built = await offers.BuildAsync(version, recipient, cultureName, ct);
            choices.Add(new StructuredFormChoice(
                row.DefinitionId,
                row.VersionId,
                row.Number,
                row.Name,
                row.Prefix,
                version.Questions.Count,
                built.OptionCounts,
                built.Problems));
        }

        return activePage.WithItems(choices);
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

        var version = FormVersionCreator.ToStructuredVersion(row);
        var cultureName = recipient.UserId is { } userId ? await cultures.FindByUserIdAsync(userId, ct) : null;
        var built = await offers.BuildAsync(version, recipient, cultureName, ct);
        return built.ToSendableForm(version);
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
