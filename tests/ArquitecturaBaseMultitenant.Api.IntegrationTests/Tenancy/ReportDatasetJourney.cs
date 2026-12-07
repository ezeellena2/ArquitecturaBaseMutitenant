using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Lo que comparten los tests de los datasets de reporte (ADR 0074, pilar 2): dos organizaciones de la misma dueña, la siembra en
/// una de ellas y el motor registrado con las consultas base registradas.
/// </summary>
internal static class ReportDatasetJourney
{
    internal static readonly DateTime NowUtc = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>El dataset registrado con esa clave: su permiso, su módulo y un texto para su nombre y cada columna.</summary>
    internal static async Task AssertDeclaredAsync(ApiFactory factory, string id, IReadOnlyList<string> permissions, string? module)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dataset = scope.ServiceProvider.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets)
            .Single(item => item.Id == id);
        Assert.Equal(permissions, dataset.Permissions);
        Assert.Equal(module, dataset.Module);
        Assert.NotEqual(dataset.Id, ReportTexts.Name(dataset, System.Globalization.CultureInfo.CurrentUICulture));
        foreach (var key in dataset.Dimensions.Select(item => item.Key).Concat(dataset.Metrics.Select(item => item.Key)))
            Assert.NotEqual(key, ReportTexts.Column(dataset, key, System.Globalization.CultureInfo.CurrentUICulture));
    }

    internal static ReportQuery Query(string dataset, IReadOnlyList<ReportFilter> filters, IReadOnlyList<string> groupBy,
        params string[] metrics) =>
        new(dataset, 1, filters, [.. groupBy.Select(key => new ReportGrouping(key))],
            [.. (metrics.Length == 0 ? ["count"] : metrics).Select(key => new ReportMetricSelection(key))], []);

    internal static async Task<ReportResult> RunAsync(ApiFactory factory, Guid tenantId, ReportQuery query, bool named = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var result = await services.GetRequiredService<IReportExecutor>().RunAsync(query, new ReportRun(50, Named: named), Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    internal static async Task<(Guid Owner, Guid Own, Guid Other)> TwoOrganizationsAsync(ApiFactory factory, string name)
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        return (owner.UserId, await OrganizationJourney.StageAsync(factory, owner, name + " propia", Ct),
            await OrganizationJourney.StageAsync(factory, owner, name + " ajena", Ct));
    }

    internal static async Task SeedAsync(ApiFactory factory, Guid tenantId, Action<ApplicationDbContext> seed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            seed(services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Las filas de dos columnas (texto y número) ordenadas por el texto.</summary>
    internal static IEnumerable<(string, decimal)> Pairs(ReportResult result) =>
        result.Rows.Select(row => ((string)row[0]!, (decimal)row[1]!)).OrderBy(row => row.Item1, StringComparer.Ordinal);

    /// <summary>Las filas de tres columnas (texto y dos números) ordenadas por el texto.</summary>
    internal static IEnumerable<(string, decimal, decimal)> Triples(ReportResult result) =>
        result.Rows.Select(row => ((string)row[0]!, (decimal)row[1]!, (decimal)row[2]!)).OrderBy(row => row.Item1, StringComparer.Ordinal);
}
