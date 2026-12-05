using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using FormCatalogCondition = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogCondition;
using FormCatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Los filtros contra su fuente (C2, C5 y C12 de la E12): cada condición usa una columna y un operador de la fuente, con valores
/// que existen en la organización; uno de miembros con condiciones pide la persona de ejemplo, y una de otra organización no
/// sirve. Al leer, sin el canal un catálogo de contactos queda en <c>ChannelUnavailable</c>, y un rol que ya no existe, en
/// <c>RoleMissing</c>, sin su nombre.
/// </summary>
public sealed class FormCatalogFiltersPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly Guid Sales = Guid.NewGuid();
    private static readonly Guid North = Guid.NewGuid();
    private static readonly Guid Laura = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();

    [Fact]
    public async Task Valid_member_filters_keep_their_conditions_and_the_sample_person()
    {
        var decided = await Policy().DecideAsync(FormCatalogSource.Members, Filters(
            Condition(MembersCatalogSource.Role, FormCatalogOperators.HasAny, Sales.ToString()),
            Condition(MembersCatalogSource.Company, FormCatalogOperators.HasNone, North.ToString()),
            Condition(MembersCatalogSource.Name, FormCatalogOperators.Contains, "Ríos"),
            Condition(MembersCatalogSource.Active, FormCatalogOperators.Is, "true")) with
        { Detail = MembersCatalogSource.Role },
            Laura, Ct);

        Assert.True(decided.IsSuccess, decided.IsFailure ? decided.Error.Code : null);
        Assert.Equal(Laura, decided.Value.SampleId);
        Assert.Equal("Ríos", decided.Value.Conditions[2].Values[0]);
        Assert.Equal(MembersCatalogSource.Role, decided.Value.Detail);
    }

    [Theory]
    [InlineData("email", FormCatalogOperators.Contains, "a")]
    [InlineData(MembersCatalogSource.Role, FormCatalogOperators.Contains, "a")]
    [InlineData(MembersCatalogSource.Role, FormCatalogOperators.HasAny, "not-an-id")]
    [InlineData(MembersCatalogSource.Active, FormCatalogOperators.Is, "yes")]
    [InlineData(MembersCatalogSource.Name, FormCatalogOperators.EqualTo, "")]
    public async Task A_column_operator_or_value_outside_the_source_marks_its_condition(string column, string op, string value)
    {
        var decided = await Policy().DecideAsync(FormCatalogSource.Members, Filters(
            Condition(MembersCatalogSource.Active, FormCatalogOperators.Is, "true"), Condition(column, op, value)), Laura, Ct);

        AssertField(decided, FormCatalogErrors.FiltersInvalidCode, "conditions.1");
    }

    [Fact]
    public async Task A_role_or_company_that_isnt_in_the_organization_marks_its_condition()
    {
        var role = await Policy().DecideAsync(FormCatalogSource.Members, Filters(
            Condition(MembersCatalogSource.Role, FormCatalogOperators.HasAny, Sales.ToString(), Guid.NewGuid().ToString())), Laura, Ct);
        AssertField(role, FormCatalogErrors.FiltersInvalidCode, "conditions.0");

        var company = await Policy().DecideAsync(FormCatalogSource.Members, Filters(
            Condition(MembersCatalogSource.Active, FormCatalogOperators.Is, "false"),
            Condition(MembersCatalogSource.Company, FormCatalogOperators.HasAny, Guid.NewGuid().ToString())), Laura, Ct);
        AssertField(company, FormCatalogErrors.FiltersInvalidCode, "conditions.1");
    }

    [Fact]
    public async Task Detail_sort_and_source_version_are_checked_against_the_source()
    {
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, Filters() with { Detail = MembersCatalogSource.Active }, null, Ct),
            FormCatalogErrors.FiltersInvalidCode, "detail");
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, Filters() with { Sort = new(MembersCatalogSource.Role, false) }, null, Ct),
            FormCatalogErrors.FiltersInvalidCode, "sort");
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, Filters() with { SourceVersion = 2 }, null, Ct),
            FormCatalogErrors.FiltersInvalidCode, "sourceVersion");
        AssertField(await Policy().DecideAsync(FormCatalogSource.Contacts, Filters(
                Condition(ContactsCatalogSource.Name, FormCatalogOperators.Contains, "Ana")), null, Ct),
            FormCatalogErrors.FiltersInvalidCode, "conditions.0");
        Assert.Equal(FormCatalogErrors.WrongSourceCode, (await Policy().DecideAsync(FormCatalogSource.Manual, Filters(), null, Ct)).Error.Code);
    }

    [Fact]
    public async Task Member_conditions_need_a_sample_person_of_the_organization_and_a_customer_must_be_in_Customers()
    {
        var conditions = Filters(Condition(MembersCatalogSource.Active, FormCatalogOperators.Is, "true"));
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, conditions, null, Ct), FormCatalogErrors.SampleRequiredCode,
            "sampleMemberId");
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, conditions, Guid.NewGuid(), Ct),
            FormCatalogErrors.SampleMemberNotFoundCode, "sampleMemberId");
        // Sin condiciones no hace falta la persona de ejemplo.
        Assert.True((await Policy().DecideAsync(FormCatalogSource.Members, Filters(), null, Ct)).IsSuccess);

        var tags = Filters(Condition(ContactsCatalogSource.Tags, FormCatalogOperators.HasAny, "VIP"));
        Assert.True((await Policy().DecideAsync(FormCatalogSource.Contacts, tags, Customer, Ct)).IsSuccess);
        AssertField(await Policy().DecideAsync(FormCatalogSource.Contacts, tags, Guid.NewGuid(), Ct),
            FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");
        AssertField(await Policy(channel: false).DecideAsync(FormCatalogSource.Contacts, tags, Customer, Ct),
            FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");
    }

    [Fact]
    public async Task Reading_without_the_channel_gives_ChannelUnavailable_and_a_missing_role_gives_RoleMissing_without_its_name()
    {
        var missing = Guid.NewGuid();
        var contacts = Summary(FormCatalogSource.Contacts, new FormCatalogFilters(ContactsCatalogSource.Version, [], true, null, null, null));
        var members = Summary(FormCatalogSource.Members, new FormCatalogFilters(MembersCatalogSource.Version,
            [new FormCatalogCondition(MembersCatalogSource.Role, FormCatalogOperators.HasAny, [Sales.ToString(), missing.ToString()])],
            true, null, null, Laura));
        var outdated = Summary(FormCatalogSource.Members, new FormCatalogFilters(0, [], true, null, null, null));

        var off = await Policy(channel: false).DecideStatesAsync([contacts, members, outdated], Ct);
        Assert.Equal(FormCatalogUnusableReason.ChannelUnavailable, off[contacts.Id].Reason);
        Assert.Equal(FormCatalogUnusableReason.RoleMissing, off[members.Id].Reason);
        Assert.Equal([new FormCatalogReference(Sales, "Ventas")], off[members.Id].Roles);
        Assert.Equal(FormCatalogUnusableReason.SourceOutdated, off[outdated.Id].Reason);

        var on = await Policy().DecideStatesAsync([contacts], Ct);
        Assert.Null(on[contacts.Id].Reason);
    }

    /// <summary>
    /// KAN-158 y KAN-159 en el detalle: la muestra guardada sigue las reglas de las listas de ejemplos. Sin el permiso del canal, el
    /// cliente de ejemplo llega sin nombre, y sin <c>users.read</c>, la persona de ejemplo llega sin sus empresas; las dos conservan
    /// su id, así guardar el catálogo no las pierde.
    /// </summary>
    [Fact]
    public async Task The_saved_sample_follows_the_rules_of_the_sample_lists()
    {
        Assert.Equal(new FormCatalogSample(Customer, "Ana", null),
            await Policy().FindVisibleSampleAsync(FormCatalogSource.Contacts, Customer, Ct));
        Assert.Equal(new FormCatalogSample(Customer, string.Empty, null),
            await Policy(restricted: true).FindVisibleSampleAsync(FormCatalogSource.Contacts, Customer, Ct));

        Assert.Equal(new FormCatalogSample(Laura, "Laura Ríos", "Norte"),
            await Policy(granted: Permissions.Users.Read).FindVisibleSampleAsync(FormCatalogSource.Members, Laura, Ct));
        Assert.Equal(new FormCatalogSample(Laura, "Laura Ríos", null),
            await Policy().FindVisibleSampleAsync(FormCatalogSource.Members, Laura, Ct));
        Assert.Equal(new FormCatalogSample(Laura, "Laura Ríos", null),
            await Policy(granted: Permissions.Users.Read, signedIn: false).FindVisibleSampleAsync(FormCatalogSource.Members, Laura, Ct));

        Assert.Null(await Policy(restricted: true).FindVisibleSampleAsync(FormCatalogSource.Contacts, Guid.NewGuid(), Ct));
        Assert.Null(await Policy().FindVisibleSampleAsync(FormCatalogSource.Members, Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task Saving_without_a_sample_keeps_the_stored_one_and_still_checks_it()
    {
        var tags = Filters(Condition(ContactsCatalogSource.Tags, FormCatalogOperators.HasAny, "VIP"));
        var kept = await Policy().DecideAsync(FormCatalogSource.Contacts, tags, null, Customer, Ct);
        Assert.True(kept.IsSuccess, kept.IsFailure ? kept.Error.Code : null);
        Assert.Equal(Customer, kept.Value.SampleId);
        AssertField(await Policy().DecideAsync(FormCatalogSource.Contacts, tags, null, Guid.NewGuid(), Ct),
            FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");

        var conditions = Filters(Condition(MembersCatalogSource.Active, FormCatalogOperators.Is, "true"));
        Assert.Equal(Laura, (await Policy().DecideAsync(FormCatalogSource.Members, conditions, null, Laura, Ct)).Value.SampleId);
        AssertField(await Policy().DecideAsync(FormCatalogSource.Members, conditions, null, Guid.NewGuid(), Ct),
            FormCatalogErrors.SampleMemberNotFoundCode, "sampleMemberId");
    }

    /// <summary>
    /// KAN-158 al guardar: sin el permiso del canal, elegir un cliente de ejemplo da el mismo error exista o no, y el guardado, sin
    /// elegir o reenviado como lo deja el detalle, queda sin leerse, así quien no lo ve no lo borra ni lo cambia.
    /// </summary>
    [Fact]
    public async Task Without_the_channel_permission_a_customer_cannot_be_chosen_and_the_stored_one_stays()
    {
        var restricted = Policy(restricted: true);
        var tags = Filters(Condition(ContactsCatalogSource.Tags, FormCatalogOperators.HasAny, "VIP"));
        var unknown = Guid.NewGuid();
        foreach (var chosen in new[] { Customer, unknown })
        {
            AssertField(await restricted.DecideAsync(FormCatalogSource.Contacts, tags, chosen, Ct),
                FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");
        }
        AssertField(await restricted.DecideAsync(FormCatalogSource.Contacts, tags, Customer, unknown, Ct),
            FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");

        // El guardado puede no existir más: sin el permiso no se lee, así que tampoco se sabe.
        foreach (var (sent, stored) in new (Guid? Sent, Guid Stored)[] { (null, Customer), (Customer, Customer), (null, unknown), (unknown, unknown) })
        {
            var kept = await restricted.DecideAsync(FormCatalogSource.Contacts, tags, sent, stored, Ct);
            Assert.True(kept.IsSuccess, kept.IsFailure ? kept.Error.Code : null);
            Assert.Equal(stored, kept.Value.SampleId);
        }
        Assert.True((await restricted.DecideAsync(FormCatalogSource.Contacts, tags, null, null, Ct)).IsSuccess);
    }

    private static FormCatalogFiltersPolicy Policy(bool channel = true, bool restricted = false, string? granted = null,
        bool signedIn = true) =>
        new(new Directory(), new Contacts(channel, restricted), new Granted(granted), new Signed(signedIn ? Guid.NewGuid() : null));

    private static FormCatalogFiltersInput Filters(params FormCatalogConditionInput[] conditions) =>
        new(MembersCatalogSource.Version, conditions, true, null, null);

    private static FormCatalogConditionInput Condition(string column, string op, params string[] values) => new(column, op, values);

    private static FormCatalogStoredRow Summary(FormCatalogSource source, FormCatalogFilters filters) =>
        new(Guid.NewGuid(), "Catálogo", null, source, FormCatalogValueType.Text, filters, true, 0, 0, DateTime.UnixEpoch, null, 1);

    private static void AssertField<T>(Result<T> result, string code, string field)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal([field], Assert.IsType<ValidationError>(result.Error).Errors.Keys);
    }

    private sealed class Directory : IMemberDirectoryReader
    {
        public Task<MemberDirectoryResponse> ListAsync(MemberDirectoryQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<MemberDirectorySampleRow?> FindSampleAsync(Guid memberId, CancellationToken ct) =>
            Task.FromResult(memberId == Laura ? new MemberDirectorySampleRow(Laura, "Laura Ríos", ["Norte"], ["Ventas"]) : null);

        public Task<PagedResult<MemberDirectorySampleRow>> ListSamplesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<MemberDirectoryNameRow>> ListRolesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<MemberDirectoryNameRow>> ListCompaniesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListRolesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([.. ids.Where(id => id == Sales).Select(id => new MemberDirectoryNameRow(id, "Ventas"))]);

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([.. ids.Where(id => id == North).Select(id => new MemberDirectoryNameRow(id, "Norte"))]);

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesMatchingAsync(string search, IReadOnlyCollection<Guid> ids,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<MemberDirectoryAccountRow>> ListAccountsMatchingAsync(string search, IReadOnlyCollection<Guid> userIds,
            CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Contacts(bool channel, bool restricted) : IStructuredContactSource
    {
        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(channel);

        public Task<bool> IsRestrictedForCurrentUserAsync(CancellationToken ct) => Task.FromResult(restricted);

        public Task<StructuredContactPage> ListAsync(StructuredContactQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<StructuredContact?> FindAsync(Guid contactId, CancellationToken ct) =>
            Task.FromResult(channel && contactId == Customer ? new StructuredContact(Customer, "Ana", ["VIP"]) : null);

        public Task<PagedResult<StructuredContact>> ListPageAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<StructuredContactTag>> ListTagsAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> ListNamesByIdAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StructuredContactName>> ListNamesMatchingAsync(string search, IReadOnlyCollection<Guid> contactIds,
            CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Granted(string? allowed) : IPermissionService
    {
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(permission == allowed);

        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Signed(Guid? userId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public Access? Access => Domain.Users.Access.Business;
    }
}
