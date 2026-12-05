using System.Collections.ObjectModel;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Quién cargó las respuestas, con nombre (E15, B5 y precisiones 6 y 7). Forms guarda ids y nunca lee tablas de la cuenta ni de
/// WhatsApp: el nombre de una cuenta sale de <see cref="IUserDisplayNameReader"/>, que también nombra a un miembro que se fue, y el de
/// un cliente, de <see cref="IStructuredContactSource"/>; un pedido de cada uno por página, y ninguno si no hay a quién nombrar. Sin
/// dato (una cuenta dada de baja, un contacto sin nombre o sin WhatsApp), el nombre va en <c>null</c>. Buscar en «Cargó» busca por
/// nombre entre quienes cargaron, con un pedido por lector.
/// </summary>
internal sealed class FormRecordRespondentResolver(IUserDisplayNameReader accounts, IMemberDirectoryReader members,
    IStructuredContactSource contacts)
{
    /// <summary>Los nombres de quienes cargaron esas respuestas, con un pedido por lector.</summary>
    public async Task<FormRecordRespondentNames> FindNamesAsync(IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents,
        CancellationToken ct)
    {
        var (userIds, contactIds) = Split(respondents);
        return new FormRecordRespondentNames(
            userIds.Length == 0 ? ReadOnlyDictionary<Guid, string>.Empty : await accounts.FindAsync(userIds, ct),
            contactIds.Length == 0 ? ReadOnlyDictionary<Guid, string>.Empty : await contacts.ListNamesByIdAsync(contactIds, ct));
    }

    /// <summary>
    /// De quienes cargaron, las cuentas de quienes son o fueron miembros y los clientes cuyo nombre contiene el texto, por nombre; sin
    /// texto, nadie. Se busca entre ellos y no entre los primeros de la organización: quien cargó aparece aunque muchos se llamen igual.
    /// </summary>
    public async Task<IReadOnlyList<FormRecordRespondentMatch>> SearchAsync(string? search,
        IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents, CancellationToken ct)
    {
        var (userIds, contactIds) = Split(respondents);
        if (string.IsNullOrWhiteSpace(search)) return [];
        IReadOnlyList<MemberDirectoryAccountRow> found = userIds.Length == 0
            ? []
            : await members.ListAccountsMatchingAsync(search, userIds, ct);
        IReadOnlyList<StructuredContactName> customers = contactIds.Length == 0
            ? []
            : await contacts.ListNamesMatchingAsync(search, contactIds, ct);
        return
        [
            .. found.Select(account => new FormRecordRespondentMatch(FormRespondentKind.Member, account.UserId, account.Name)),
            .. customers.Select(contact => new FormRecordRespondentMatch(FormRespondentKind.Contact, contact.Id, contact.Name)),
        ];
    }

    // Las cuentas y los clientes con id, cada uno una vez: una cuenta ya borrada no tiene a quién nombrar ni buscar.
    private static (Guid[] UserIds, Guid[] ContactIds) Split(IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents)
    {
        ArgumentNullException.ThrowIfNull(respondents);
        var known = respondents.Where(respondent => respondent.Id is not null).Distinct().ToArray();
        return (Ids(known, FormRespondentKind.Member), Ids(known, FormRespondentKind.Contact));
    }

    private static Guid[] Ids(IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents, FormRespondentKind kind) =>
        [.. respondents.Where(respondent => respondent.Kind == kind).Select(respondent => respondent.Id!.Value)];
}
