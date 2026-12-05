using System.Collections.ObjectModel;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Quién cargó las respuestas, con nombre (E15, B5 y precisiones 6 y 7). Forms guarda ids y nunca lee tablas de la cuenta ni de
/// WhatsApp: el nombre de una cuenta sale de <see cref="IUserDisplayNameReader"/>, que también nombra a un miembro que se fue, y el de
/// un cliente, de <see cref="IStructuredContactSource"/>; un pedido de cada uno por página, y ninguno si no hay a quién nombrar. Sin
/// dato (una cuenta dada de baja, un contacto sin nombre o sin WhatsApp), el nombre va en <c>null</c>. Buscar en «Cargó» pide a cada
/// lector hasta <see cref="SearchLimit"/> personas por nombre.
/// </summary>
internal sealed class FormRecordRespondentResolver(IUserDisplayNameReader accounts, IMemberDirectoryReader members,
    IStructuredContactSource contacts)
{
    /// <summary>Cuántas cuentas y cuántos clientes trae, como mucho cada lector, buscar en «Cargó» por nombre (precisión 7).</summary>
    public const int SearchLimit = 100;

    /// <summary>Los nombres de quienes cargaron esas respuestas, con un pedido por lector.</summary>
    public async Task<FormRecordRespondentNames> FindNamesAsync(IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(respondents);
        var known = respondents.Where(respondent => respondent.Id is not null).Distinct().ToArray();
        var userIds = Ids(known, FormRespondentKind.Member);
        var contactIds = Ids(known, FormRespondentKind.Contact);
        return new FormRecordRespondentNames(
            userIds.Length == 0 ? ReadOnlyDictionary<Guid, string>.Empty : await accounts.FindAsync(userIds, ct),
            contactIds.Length == 0 ? ReadOnlyDictionary<Guid, string>.Empty : await contacts.ListNamesByIdAsync(contactIds, ct));
    }

    /// <summary>
    /// Las cuentas de quienes son o fueron miembros y los clientes cuyo nombre contiene el texto, hasta <see cref="SearchLimit"/> de
    /// cada uno y por nombre; sin texto, nadie.
    /// </summary>
    public async Task<IReadOnlyList<FormRecordRespondentMatch>> SearchAsync(string? search, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(search)) return [];
        var found = await members.ListAccountsMatchingAsync(search, SearchLimit, ct);
        var customers = await contacts.ListNamesMatchingAsync(search, SearchLimit, ct);
        return
        [
            .. found.Select(account => new FormRecordRespondentMatch(FormRespondentKind.Member, account.UserId, account.Name)),
            .. customers.Select(contact => new FormRecordRespondentMatch(FormRespondentKind.Contact, contact.Id, contact.Name)),
        ];
    }

    private static Guid[] Ids(IEnumerable<(FormRespondentKind Kind, Guid? Id)> respondents, FormRespondentKind kind) =>
        [.. respondents.Where(respondent => respondent.Kind == kind).Select(respondent => respondent.Id!.Value)];
}
