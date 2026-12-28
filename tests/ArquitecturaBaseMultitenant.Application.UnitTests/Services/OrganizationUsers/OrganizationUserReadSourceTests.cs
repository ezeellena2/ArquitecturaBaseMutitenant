using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OrganizationUsers;

/// <summary>
/// Qué le llega a la IA de cada persona de una lista: lo que hace falta para contestar y los identificadores que pide otra lectura, sin lo
/// que se repite en las veinte filas.
/// </summary>
public sealed class OrganizationUserReadSourceTests
{
    private static readonly OrganizationUserRoleRow Sales = new(Guid.NewGuid(), "Vendedores", false, RoleScope.Organization, null);
    private static readonly OrganizationUserCompanyRow Company = new(Guid.NewGuid(), "Delta Norte S.A.", CompanyMembershipStatus.Active,
        [new(Guid.NewGuid(), "Administrador", true, RoleScope.AnyCompany, null)]);

    [Fact]
    public void A_person_with_a_name_carries_it_with_the_ids_other_reads_ask_for()
    {
        var row = Person("Bruno Díaz", "bruno@example.test", OrganizationUserState.Active);

        var item = Item(row);

        Assert.Equal((row.MemberId, "Bruno Díaz", "bruno@example.test"), (item.GetProperty("memberId").GetGuid(),
            item.GetProperty("displayName").GetString(), item.GetProperty("email").GetString()));
        var role = Assert.Single(item.GetProperty("roles").EnumerateArray());
        Assert.Equal((Sales.Id, "Vendedores"), (role.GetProperty("id").GetGuid(), role.GetProperty("name").GetString()));
        var company = Assert.Single(item.GetProperty("companies").EnumerateArray());
        Assert.Equal((Company.CompanyId, "Delta Norte S.A."), (company.GetProperty("companyId").GetGuid(), company.GetProperty("companyName").GetString()));
        Assert.Equal(Company.Roles[0].Id, Assert.Single(company.GetProperty("roles").EnumerateArray()).GetProperty("id").GetGuid());
    }

    /// <summary>A quien no tiene nombre la pantalla lo nombra con su correo: a la IA le llega una sola vez, y la persona queda anotada igual.</summary>
    [Fact]
    public void Someone_invited_by_email_is_named_once_and_is_still_noted()
    {
        var row = Person("ana@example.test", "ana@example.test", OrganizationUserState.Invited);

        var item = Item(row);

        Assert.Equal("ana@example.test", item.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("displayName").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("invitedByPhone").ValueKind);
        Assert.Equal(["id", "name"], Assert.Single(item.GetProperty("roles").EnumerateArray()).EnumerateObject().Select(field => field.Name));
        Assert.Contains("ana@example.test", OrganizationUserReadSource.ProjectUsers(Page(row)).SubjectLabels);
    }

    [Fact]
    public void Someone_invited_by_phone_says_so_without_the_number()
    {
        var item = Item(Person("+5491134567812", null, OrganizationUserState.Invited));

        Assert.True(item.GetProperty("invitedByPhone").GetBoolean());
        Assert.DoesNotContain("34567812", item.GetRawText(), StringComparison.Ordinal);
    }

    private static OrganizationUserResponse Person(string name, string? email, OrganizationUserState state) =>
        new(Guid.NewGuid(), null, name, email is null ? null : Email.Create(email).Value, state, false, [Sales], [Company], null, null, null, 1,
            new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), null);

    private static PagedResult<OrganizationUserResponse> Page(OrganizationUserResponse row) => new([row], 1, 20, 1);

    private static JsonElement Item(OrganizationUserResponse row) => Assert.Single(JsonSerializer
        .SerializeToElement(OrganizationUserReadSource.ProjectUsers(Page(row)).Data, JsonSerializerOptions.Web).GetProperty("items").EnumerateArray());
}
