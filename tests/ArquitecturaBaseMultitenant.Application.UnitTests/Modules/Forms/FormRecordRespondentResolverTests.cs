using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B5 (precisiones 6 y 7): los nombres de quienes cargaron una página salen con un pedido por lector, sin repetir ids y sin
/// pedir nada si no hay a quién nombrar; sin dato, el nombre va en <c>null</c> (el front dice «Persona sin información» o
/// «Cliente»). Buscar en «Cargó» pide a cada lector, una vez, los de quienes cargaron cuyo nombre contiene el texto.
/// </summary>
public sealed class FormRecordRespondentResolverTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Gone = Guid.NewGuid();
    private static readonly Guid Carla = Guid.NewGuid();
    private static readonly Guid Unnamed = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Names_a_page_with_one_request_per_reader_and_leaves_without_data_in_null()
    {
        var (resolver, accounts, _, contacts) = Resolver();

        var names = await resolver.FindNamesAsync(
        [
            (FormRespondentKind.Member, Ana), (FormRespondentKind.Member, Ana), (FormRespondentKind.Member, Gone),
            (FormRespondentKind.Member, null), (FormRespondentKind.Contact, Carla), (FormRespondentKind.Contact, Unnamed),
            (FormRespondentKind.Contact, Carla),
        ], Ct);

        // Un pedido por lector para toda la página, con cada id una vez.
        Assert.Single(accounts.Requests);
        Assert.Equal(new[] { Ana, Gone }.Order(), accounts.Requests[0].Order());
        Assert.Single(contacts.Requests);
        Assert.Equal(new[] { Carla, Unnamed }.Order(), contacts.Requests[0].Order());

        Assert.Equal("Ana Ríos", names.Respondent(FormRespondentKind.Member, Ana).Name);
        // Una cuenta dada de baja no tiene nombre; la que se borró del todo ya no tiene id.
        Assert.Null(names.Respondent(FormRespondentKind.Member, Gone).Name);
        var erased = names.Respondent(FormRespondentKind.Member, null);
        Assert.Null(erased.Id);
        Assert.Null(erased.Name);
        Assert.Equal("Carla", names.Respondent(FormRespondentKind.Contact, Carla).Name);
        Assert.Null(names.Respondent(FormRespondentKind.Contact, Unnamed).Name);
        // El mismo id como otra clase de persona no toma el nombre ajeno.
        Assert.Null(names.Respondent(FormRespondentKind.Contact, Ana).Name);
    }

    [Fact]
    public async Task Without_anyone_to_name_it_asks_no_reader()
    {
        var (resolver, accounts, _, contacts) = Resolver();

        var names = await resolver.FindNamesAsync([(FormRespondentKind.Member, null), (FormRespondentKind.Contact, null)], Ct);

        Assert.Empty(accounts.Requests);
        Assert.Empty(contacts.Requests);
        Assert.Null(names.Respondent(FormRespondentKind.Contact, null).Name);
    }

    [Fact]
    public async Task A_search_asks_each_reader_once_among_who_loaded_without_a_limit_by_name()
    {
        var (resolver, _, directory, contacts) = Resolver();

        var found = await resolver.SearchAsync("  ana ",
        [
            (FormRespondentKind.Member, Ana), (FormRespondentKind.Member, Gone), (FormRespondentKind.Member, Ana),
            (FormRespondentKind.Member, null), (FormRespondentKind.Contact, Carla), (FormRespondentKind.Contact, Unnamed),
        ], Ct);

        // Cada lector busca solo entre quienes cargaron, cada uno una vez: no entre los primeros de la organización con ese nombre.
        var account = Assert.Single(directory.Searches);
        Assert.Equal("  ana ", account.Search);
        Assert.Equal(new[] { Ana, Gone }.Order(), account.Among.Order());
        var customer = Assert.Single(contacts.Searches);
        Assert.Equal("  ana ", customer.Search);
        Assert.Equal(new[] { Carla, Unnamed }.Order(), customer.Among.Order());
        Assert.Equal([(FormRespondentKind.Member, Ana, "Ana Ríos"), (FormRespondentKind.Contact, Carla, "Carla")],
            found.Select(match => (match.Kind, match.Id, match.Name)));
    }

    [Fact]
    public async Task A_search_without_anyone_of_a_kind_asks_only_the_other_reader()
    {
        var (resolver, _, directory, contacts) = Resolver();

        var found = await resolver.SearchAsync("carla", [(FormRespondentKind.Contact, Carla), (FormRespondentKind.Member, null)], Ct);

        Assert.Empty(directory.Searches);
        Assert.Single(contacts.Searches);
        Assert.Equal([(FormRespondentKind.Contact, Carla, "Carla")], found.Select(match => (match.Kind, match.Id, match.Name)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_search_finds_nobody_without_asking(string? search)
    {
        var (resolver, _, directory, contacts) = Resolver();

        Assert.Empty(await resolver.SearchAsync(search, [(FormRespondentKind.Member, Ana), (FormRespondentKind.Contact, Carla)], Ct));
        Assert.Empty(directory.Searches);
        Assert.Empty(contacts.Searches);
    }

    private static (FormRecordRespondentResolver Resolver, Accounts Accounts, Directory Directory, Contacts Contacts) Resolver()
    {
        var accounts = new Accounts();
        var directory = new Directory();
        var contacts = new Contacts();
        return (new FormRecordRespondentResolver(accounts, directory, contacts), accounts, directory, contacts);
    }

    private sealed class Accounts : IUserDisplayNameReader
    {
        public Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            FindAsync(userIds, cancellationToken);

        public List<IReadOnlyCollection<Guid>> Requests { get; } = [];

        public Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        {
            Requests.Add(userIds);
            return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                userIds.Where(id => id == Ana).ToDictionary(id => id, _ => "Ana Ríos"));
        }
    }

    private sealed class Directory : IMemberDirectoryReader
    {
        public List<(string Search, IReadOnlyCollection<Guid> Among)> Searches { get; } = [];

        public Task<IReadOnlyList<MemberDirectoryAccountRow>> ListAccountsMatchingAsync(string search, IReadOnlyCollection<Guid> userIds,
            CancellationToken ct)
        {
            Searches.Add((search, userIds));
            return Task.FromResult<IReadOnlyList<MemberDirectoryAccountRow>>([new MemberDirectoryAccountRow(Ana, "Ana Ríos")]);
        }

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesMatchingAsync(string search, IReadOnlyCollection<Guid> ids,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<MemberDirectoryResponse> ListAsync(MemberDirectoryQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<MemberDirectorySampleRow?> FindSampleAsync(Guid memberId, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<MemberDirectorySampleRow>> ListSamplesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<MemberDirectoryNameRow>> ListRolesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<MemberDirectoryNameRow>> ListCompaniesAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListRolesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MemberDirectoryNameRow>> ListCompaniesByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class Contacts : IStructuredContactSource
    {
        public List<IReadOnlyCollection<Guid>> Requests { get; } = [];

        public List<(string Search, IReadOnlyCollection<Guid> Among)> Searches { get; } = [];

        public Task<IReadOnlyDictionary<Guid, string>> ListNamesByIdAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken ct)
        {
            Requests.Add(contactIds);
            return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                contactIds.Where(id => id == Carla).ToDictionary(id => id, _ => "Carla"));
        }

        public Task<IReadOnlyList<StructuredContactName>> ListNamesMatchingAsync(string search, IReadOnlyCollection<Guid> contactIds,
            CancellationToken ct)
        {
            Searches.Add((search, contactIds));
            return Task.FromResult<IReadOnlyList<StructuredContactName>>([new StructuredContactName(Carla, "Carla")]);
        }

        public Task<bool> IsAvailableAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> IsRestrictedForCurrentUserAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<StructuredContactPage> ListAsync(StructuredContactQuery query, CancellationToken ct) => throw new NotSupportedException();

        public Task<StructuredContact?> FindAsync(Guid contactId, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<StructuredContact>> ListPageAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<StructuredContactTag>> ListTagsAsync(PagedRequest request, CancellationToken ct) => throw new NotSupportedException();
    }
}
