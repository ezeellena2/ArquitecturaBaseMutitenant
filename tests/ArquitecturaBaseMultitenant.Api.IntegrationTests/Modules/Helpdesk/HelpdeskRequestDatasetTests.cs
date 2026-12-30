using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy.ReportDatasetJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>SP-13. El reporte cuenta pedidos de una organización sin proyectar contenido ni atribuir credenciales a personas.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskRequestDatasetTests(ApiFactory factory)
{
    private const string Key = "helpdesk_requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_an_installed_helpdesk_declares_the_organization_report_for_authorized_channels()
    {
        using var absent = factory.WithWebHostBuilder(builder => builder.UseSetting("Helpdesk:Jira:BaseUrl", string.Empty));
        await using var disabled = absent.Services.CreateAsyncScope();
        Assert.DoesNotContain(disabled.ServiceProvider.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets),
            dataset => dataset.Key == Key);

        using var installed = HelpdeskTestHost.Installed(factory);
        await using var scope = installed.Services.CreateAsyncScope();
        var definition = Assert.Single(scope.ServiceProvider.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets),
            dataset => dataset.Id == Key + "@1");
        Assert.Equal(HelpdeskFeature.Key, definition.Module);
        Assert.Equal(Access.Business, definition.Access);
        Assert.Equal([Permissions.Helpdesk.ReadAll], definition.Permissions);
        Assert.True(definition.Exposure.Allows(CapabilityChannel.Assistant, Access.Business));
        Assert.True(definition.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        Assert.False(definition.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business));
        Assert.Equal(["created_at", "origin", "person", "status", "type"], definition.Dimensions.Select(item => item.Key).Order(StringComparer.Ordinal));
        Assert.Equal("count", Assert.Single(definition.Metrics).Key);
        var result = await scope.ServiceProvider.GetRequiredService<IReportExecutor>().RunAsync(
            Query(Key, [], ["title"]), new ReportRun(CapabilityLimits.ReportRows), Ct);
        Assert.True(result.IsFailure);
        Assert.Equal(ReportQueryErrors.UnknownDimensionCode, result.Error.Code);
    }

    [Fact]
    public async Task Counts_only_local_requests_and_names_only_the_remaining_people()
    {
        var (owner, own, other) = await TwoOrganizationsAsync(factory, "Soporte");
        var removed = Request(Guid.NewGuid(), NowUtc);
        removed.RemoveAuthor();
        var credential = Guid.NewGuid();
        await SeedAsync(factory, own, context => context.AddRange(Request(owner, NowUtc), removed,
            HelpdeskRequest.CreateForIntegration(credential, HelpdeskRequestType.Improvement, "Mejora", "Detalle", NowUtc).Value));
        await SeedAsync(factory, other, context => context.Add(Request(owner, NowUtc)));

        using var host = HelpdeskTestHost.Installed(factory);
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(own, TenantKind.Business);
        var executor = scope.ServiceProvider.GetRequiredService<IReportExecutor>();
        var byOrigin = await ReportAsync(executor, Query(Key, [new("status", ReportFilterOperator.Eq, "Received")], ["origin"]));
        Assert.Equal([("Mcp", 1m), ("Web", 2m)], Pairs(byOrigin));
        Assert.Empty(byOrigin.SubjectUserIds);

        var byPerson = Query(Key, [], ["person"]);
        var raw = await ReportAsync(executor, byPerson);
        Assert.Equal([owner], raw.SubjectUserIds);
        Assert.Equal(2, raw.TotalRows);
        Assert.Single(raw.Rows, row => row[0] is null && (decimal)row[1]! == 2m);
        Assert.Single(raw.Rows, row => Equals(row[0], owner) && (decimal)row[1]! == 1m);
        var named = await ReportAsync(executor, byPerson, named: true);
        Assert.Equal([owner], named.SubjectUserIds);
        Assert.Single(named.Rows, row => row[0] is string { Length: > 0 } && (decimal)row[1]! == 1m);
        Assert.Single(named.Rows, row => row[0] is null && (decimal)row[1]! == 2m);

        var onlyOwner = await ReportAsync(executor, Query(Key, [new("person", ReportFilterOperator.Eq, owner.ToString("D"))], ["type"]));
        Assert.Equal([("Problem", 1m)], Pairs(onlyOwner));
    }

    [Fact]
    public async Task The_row_limit_applies_to_groups_not_to_the_requests_counted()
    {
        var (owner, own, _) = await TwoOrganizationsAsync(factory, "Soporte por día");
        await SeedAsync(factory, own, context => context.AddRange(
            Enumerable.Range(0, 51).Select(day => Request(owner, NowUtc.AddDays(-day)))));

        using var host = HelpdeskTestHost.Installed(factory);
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(own, TenantKind.Business);
        var executor = scope.ServiceProvider.GetRequiredService<IReportExecutor>();
        var total = Query(Key, [], []);
        Assert.Equal(51m, Assert.Single((await ReportAsync(executor, total)).Rows)[0]);
        var days = await ReportAsync(executor, total with { GroupBy = [new("created_at", ReportDateBucket.Day)] });
        Assert.True(days.Truncated);
        Assert.Equal(51, days.TotalRows);
        Assert.Equal(50, days.Rows.Count);
    }

    private static HelpdeskRequest Request(Guid owner, DateTime createdAtUtc) =>
        HelpdeskRequest.Create(owner, Guid.NewGuid(), HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Título privado", "Detalle privado", HelpdeskVisibility.Private, createdAtUtc).Value;

    private static async Task<ReportResult> ReportAsync(IReportExecutor executor, ReportQuery query, bool named = false)
    {
        var result = await executor.RunAsync(query, new ReportRun(CapabilityLimits.ReportRows, Named: named), Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }
}
