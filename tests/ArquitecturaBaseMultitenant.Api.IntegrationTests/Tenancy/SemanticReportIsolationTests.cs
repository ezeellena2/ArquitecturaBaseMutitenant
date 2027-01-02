using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// ADR 0074, pilar 2: el motor de reportes corre sobre la consulta base del dataset con el filtro EF y el RLS de siempre. Lo de
/// otra organización no aparece, una empresa ajena en un filtro es NotFound y las semanas se cortan en la zona de la organización.
/// Usa un dataset de prueba sobre las empresas, con PostgreSQL real.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SemanticReportIsolationTests(ApiFactory factory)
{
    private const string Zone = "America/Argentina/Buenos_Aires";

    private static readonly ReportDatasetDefinition Companies = new()
    {
        Key = "test_companies",
        Version = 1,
        Access = Access.Business,
        Permissions = [],
        Exposure = CapabilityExposure.Organization,
        Routes = [],
        Screen = "business.companies",
        CompanyDimension = "company",
        SubjectDimension = "company",
        Dimensions =
        [
            new("company", ReportDimensionType.Uuid, [ReportFilterOperator.Eq, ReportFilterOperator.In], Groupable: true, Sortable: true),
            new("name", ReportDimensionType.Text, [ReportFilterOperator.Contains], Groupable: true, Sortable: true),
            new("status", ReportDimensionType.Enum, [ReportFilterOperator.Eq], Groupable: true, Sortable: true),
            new("created_at", ReportDimensionType.Date, [ReportFilterOperator.Between], Groupable: true, Sortable: true),
        ],
        Metrics = [new("count", ReportMetricKind.Count)],
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_organization_with_data_gives_zero_rows_and_its_company_is_NotFound()
    {
        var token = Guid.NewGuid().ToString("N")[..10];
        var (own, other) = await TwoOrganizationsAsync("Reportes aislados");
        var ownCompanies = await AddCompaniesAsync(own, [$"Propia {token} A", $"Propia {token} B"]);
        var foreign = await AddCompaniesAsync(other, [$"Ajena {token} A", $"Ajena {token} B", $"Ajena {token} C"]);

        var mine = await RunAsync(own, Query([Contains(token)], [new ReportGrouping("company")]));
        Assert.True(mine.IsSuccess, mine.IsFailure ? mine.Error.Code : null);
        Assert.Equal(2, mine.Value.TotalRows);
        Assert.Equal(ownCompanies.Order(), mine.Value.Rows.Select(row => (Guid)row[0]!).Order());
        Assert.Equal(ownCompanies.Order(), mine.Value.SubjectUserIds.Order());

        // La otra organización tiene tres empresas con el mismo texto: desde la propia no se ve ninguna.
        var theirs = await RunAsync(own, Query([Contains("Ajena " + token)], [new ReportGrouping("company")]));
        Assert.True(theirs.IsSuccess);
        Assert.Equal(0, theirs.Value.TotalRows);
        Assert.Empty(theirs.Value.Rows);
        var total = await RunAsync(own, Query([Contains("Ajena " + token)], []));
        Assert.Equal(0m, total.Value.Rows.Single()[0]);

        var named = await RunAsync(own, Query([new ReportFilter("company", ReportFilterOperator.Eq, Value: foreign[0].ToString())], []));
        Assert.Equal(CompanyErrors.NotFound.Code, named.Error.Code);
        var listed = await RunAsync(own, Query([new ReportFilter("company", ReportFilterOperator.In,
            Values: [ownCompanies[0].ToString(), foreign[1].ToString()])], []));
        Assert.Equal(CompanyErrors.NotFound.Code, listed.Error.Code);
    }

    [Fact]
    public async Task A_week_is_cut_on_monday_in_the_organization_zone_and_rows_stop_at_the_limit()
    {
        var token = Guid.NewGuid().ToString("N")[..10];
        var (own, _) = await TwoOrganizationsAsync("Reportes por semana");
        var ids = await AddCompaniesAsync(own, [$"Semana {token} A", $"Semana {token} B", $"Semana {token} C"]);
        // En Buenos Aires (UTC−3): domingo 1/11 a las 22, lunes 2/11 a las 2 y domingo 8/11 a las 9.
        await CreatedAtAsync(own, ids[0], new DateTime(2026, 11, 2, 1, 0, 0, DateTimeKind.Utc));
        await CreatedAtAsync(own, ids[1], new DateTime(2026, 11, 2, 5, 0, 0, DateTimeKind.Utc));
        await CreatedAtAsync(own, ids[2], new DateTime(2026, 11, 8, 12, 0, 0, DateTimeKind.Utc));

        var weeks = await RunAsync(own, Query([Contains(token)], [new ReportGrouping("created_at", ReportDateBucket.Week)])
            with
        { Sort = [new ReportSort("created_at")] });

        Assert.True(weeks.IsSuccess, weeks.IsFailure ? weeks.Error.Code : null);
        Assert.Equal([ReportColumnType.Date, ReportColumnType.Number], weeks.Value.Columns.Select(column => column.Type));
        Assert.Equal("Report.test_companies@1.Column.created_at", weeks.Value.Columns[0].LabelKey);
        Assert.Equal([(new DateOnly(2026, 10, 26), 1m), (new DateOnly(2026, 11, 2), 2m)],
            weeks.Value.Rows.Select(row => ((DateOnly)row[0]!, (decimal)row[1]!)));

        // El 1/11 de la organización empieza el 1/11 a las 3 UTC: la primera empresa queda afuera.
        var november = await RunAsync(own, Query([Contains(token),
            new ReportFilter("created_at", ReportFilterOperator.Between, From: "2026-11-02", To: "2026-11-30")], []));
        Assert.Equal(2m, november.Value.Rows.Single()[0]);

        var top = await RunAsync(own, Query([Contains(token)], [new ReportGrouping("company")])
            with
        { Sort = [new ReportSort("count", Desc: true)] }, maxRows: 2);
        Assert.Equal(3, top.Value.TotalRows);
        Assert.Equal(2, top.Value.Rows.Count);
        Assert.True(top.Value.Truncated);

        // La descarga es todo o nada: si pasa el tope, el motor no trae filas para tirarlas.
        var whole = await RunAsync(own, Query([Contains(token)], [new ReportGrouping("company")]), maxRows: 2, wholeOnly: true);
        Assert.Equal(3, whole.Value.TotalRows);
        Assert.Empty(whole.Value.Rows);
        Assert.True(whole.Value.Truncated);

        var active = await RunAsync(own, Query([Contains(token), new ReportFilter("status", ReportFilterOperator.Eq, Value: "active")],
            [new ReportGrouping("status")]));
        Assert.Equal([["Active", 3m]], active.Value.Rows.Select(row => row.ToArray()));
    }

    [Fact]
    public async Task Permitted_companies_exclude_other_companies_of_the_same_organization_from_totals_and_groups()
    {
        var token = Guid.NewGuid().ToString("N")[..10];
        var (own, _) = await TwoOrganizationsAsync("Reportes por empresa");
        var companies = await AddCompaniesAsync(own, [$"Empresa {token} A", $"Empresa {token} B", $"Empresa {token} C"]);
        IReadOnlySet<Guid> permitted = new HashSet<Guid>([companies[0], companies[2]]);

        var grouped = await RunAsync(own, Query([Contains(token)], [new ReportGrouping("company")]), permittedCompanyIds: permitted);
        Assert.True(grouped.IsSuccess, grouped.IsFailure ? grouped.Error.Code : null);
        Assert.Equal(2, grouped.Value.TotalRows);
        Assert.Equal(new[] { companies[0], companies[2] }.Order(), grouped.Value.Rows.Select(row => (Guid)row[0]!).Order());

        var total = await RunAsync(own, Query([Contains(token)], []), permittedCompanyIds: permitted);
        Assert.True(total.IsSuccess, total.IsFailure ? total.Error.Code : null);
        Assert.Equal(2m, total.Value.Rows.Single()[0]);

        var none = await RunAsync(own, Query([Contains(token)], []), permittedCompanyIds: new HashSet<Guid>());
        Assert.True(none.IsSuccess, none.IsFailure ? none.Error.Code : null);
        Assert.Equal(0m, none.Value.Rows.Single()[0]);
    }

    private static ReportFilter Contains(string text) => new("name", ReportFilterOperator.Contains, Value: text);

    private static ReportQuery Query(IReadOnlyList<ReportFilter> filters, IReadOnlyList<ReportGrouping> groupBy) =>
        new(Companies.Key, Companies.Version, filters, groupBy, [new ReportMetricSelection("count")], []);

    private async Task<Result<ReportResult>> RunAsync(Guid tenantId, ReportQuery query, int maxRows = 50, bool wholeOnly = false,
        IReadOnlySet<Guid>? permittedCompanyIds = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var executor = ActivatorUtilities.CreateInstance<SemanticReportExecutor>(services, new ReportQueryPolicy([new CompanySource()]),
            new IReportDatasetQuery[] { new CompanyQuery(context) }, new ReportTimeZoneResolver(
                services.GetRequiredService<ICurrentUser>(), services.GetRequiredService<IUserRepository>(), new ZoneSettings(tenantId)));
        return await executor.RunAsync(query, new ReportRun(maxRows, wholeOnly) { PermittedCompanyIds = permittedCompanyIds }, Ct);
    }

    private async Task<(Guid Own, Guid Other)> TwoOrganizationsAsync(string name)
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        return (await OrganizationJourney.StageAsync(factory, owner, name + " propia", Ct),
            await OrganizationJourney.StageAsync(factory, owner, name + " ajena", Ct));
    }

    private async Task<IReadOnlyList<Guid>> AddCompaniesAsync(Guid tenantId, IReadOnlyList<string> names)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = names.Select(name => Company.Create(name, null, Zone).Value).ToArray();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var repository = services.GetRequiredService<ICompanyRepository>();
            foreach (var company in created) repository.Add(company);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return [.. created.Select(company => company.Id)];
    }

    private async Task CreatedAtAsync(Guid tenantId, Guid companyId, DateTime createdAtUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await context.Companies.Where(company => company.Id == companyId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(company => company.CreatedAtUtc, createdAtUtc), Ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private sealed class CompanySource : IReportDatasetSource
    {
        public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Companies];
    }

    private sealed class CompanyQuery(ApplicationDbContext context) : ReportDatasetQuery<Company>
    {
        public override string DatasetId => Companies.Id;

        protected override IQueryable<Company> Query() => context.Companies.AsNoTracking();

        protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
        {
            ["company"] = Field(company => company.Id),
            ["name"] = Field(company => company.Name),
            ["status"] = Field(company => company.Status),
            ["created_at"] = Field(company => company.CreatedAtUtc),
        };
    }

    private sealed class ZoneSettings(Guid tenantId) : ITenantSettingsReader
    {
        public Task<TenantSettingsRow?> FindCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TenantSettingsRow?>(new TenantSettingsRow(tenantId, "es-AR", Zone, "ARS"));
    }
}
