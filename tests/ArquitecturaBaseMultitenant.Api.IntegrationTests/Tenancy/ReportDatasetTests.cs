using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy.ReportDatasetJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// ADR 0074, pilar 2: los datasets del núcleo (members y audit_entries) cuentan agrupado lo sembrado en la organización y nada
/// de otra, y sus <c>SubjectUserIds</c> salen de la dimensión sujeto. Los de los módulos se prueban en sus carpetas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ReportDatasetTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_core_datasets_are_registered_with_their_permission_and_texts()
    {
        await AssertDeclaredAsync(factory, "members@1", [Permissions.Users.Read], module: null);
        await AssertDeclaredAsync(factory, "audit_entries@1", [Permissions.Audit.Read], module: null);
    }

    [Fact]
    public async Task Members_count_each_person_once_by_role_and_project_the_people()
    {
        var (owner, own, other) = await TwoOrganizationsAsync(factory, "Miembros");
        var first = await UserOfAsync(own, await OrganizationJourney.AddNamedMemberAsync(factory, own, "Ana Reporte", Ct));
        var second = await UserOfAsync(own, await OrganizationJourney.AddNamedMemberAsync(factory, own, "Beto Reporte", Ct));
        await OrganizationJourney.AddNamedMemberAsync(factory, other, "Ajena Reporte", Ct);

        var total = await RunAsync(factory, own, Query("members", [], []));
        Assert.Equal(3m, total.Rows.Single()[0]);

        var byRole = await RunAsync(factory, own, Query("members", [], ["role"]));
        Assert.Equal([1m, 2m], byRole.Rows.Select(row => (decimal)row[1]!).Order());
        Assert.Single(byRole.Rows, row => row[0] is null && (decimal)row[1]! == 2m);

        var byPerson = await RunAsync(factory, own, Query("members", [], ["status", "person"]));
        Assert.Equal(3, byPerson.TotalRows);
        Assert.All(byPerson.Rows, row => Assert.Equal("Active", row[0]));
        Assert.Equal(new[] { owner, first, second }.Order(), byPerson.SubjectUserIds.Order());

        // Para una persona (la tarjeta y la planilla), cada uuid agrupado vuelve con su nombre; los sujetos siguen siendo ids.
        var named = await RunAsync(factory, own, Query("members", [], ["person"]), named: true);
        Assert.Contains(named.Rows, row => (string?)row[0] == "Ana Reporte");
        Assert.Contains(named.Rows, row => (string?)row[0] == "Beto Reporte");
        Assert.DoesNotContain(named.Rows, row => row[0] is Guid);
        Assert.Equal(new[] { owner, first, second }.Order(), named.SubjectUserIds.Order());
    }

    [Fact]
    public async Task Audit_entries_count_by_kind_and_people_and_never_name_the_platform_operator()
    {
        var (owner, own, other) = await TwoOrganizationsAsync(factory, "Auditoría");
        var entity = "ReportTest" + Guid.NewGuid().ToString("N")[..8];
        var colleague = Guid.NewGuid();
        var operatorId = Guid.NewGuid();
        await SeedAsync(factory, own, context => context.AddRange(
            Entry(own, AuditActorKind.User, owner, entity), Entry(own, AuditActorKind.User, owner, entity),
            Entry(own, AuditActorKind.User, colleague, entity), Entry(own, AuditActorKind.PlatformOperator, operatorId, entity),
            Entry(own, AuditActorKind.System, null, entity)));
        await SeedAsync(factory, other, context => context.Add(Entry(other, AuditActorKind.User, owner, entity)));
        var onlyThese = new ReportFilter("entity_type", ReportFilterOperator.Eq, Value: entity);

        var byKind = await RunAsync(factory, own, Query("audit_entries", [onlyThese], ["actor_kind"], "count", "actors"));
        Assert.Equal([("PlatformOperator", 1m, 0m), ("System", 1m, 0m), ("User", 3m, 2m)], Triples(byKind));

        var byActor = await RunAsync(factory, own, Query("audit_entries", [onlyThese], ["actor"]));
        Assert.Equal(new[] { owner, colleague }.Order(), byActor.SubjectUserIds.Order());
        Assert.DoesNotContain(operatorId, byActor.Rows.Select(row => row[0]));
        Assert.Single(byActor.Rows, row => row[0] is null && (decimal)row[1]! == 2m);
    }

    private async Task<Guid> UserOfAsync(Guid tenantId, Guid memberId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.Single(member => member.Id == memberId).UserId!.Value;
    }

    private static AuditEntry Entry(Guid tenantId, AuditActorKind kind, Guid? actorId, string entityType) =>
        AuditEntry.Create(tenantId, kind, actorId, AuditAction.Created, entityType, Guid.NewGuid(), "{}", NowUtc);
}
