using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// ADR 0074, pilar 2: los cuatro datasets del primer corte (members, audit_entries, whatsapp_chats y form_catalogs) cuentan
/// agrupado lo sembrado en la organización y nada de otra, y sus <c>SubjectUserIds</c> salen de la dimensión sujeto. Corre el
/// motor registrado con las consultas base registradas, con PostgreSQL real.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ReportDatasetTests(ApiFactory factory)
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_four_datasets_are_registered_with_their_permission_module_and_texts()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var datasets = scope.ServiceProvider.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets)
            .ToDictionary(dataset => dataset.Id);

        Assert.Equal([Permissions.Users.Read], datasets["members@1"].Permissions);
        Assert.Equal([Permissions.Audit.Read], datasets["audit_entries@1"].Permissions);
        Assert.Equal([Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal], datasets["whatsapp_chats@1"].Permissions);
        Assert.Equal([Permissions.Forms.CatalogsRead], datasets["form_catalogs@1"].Permissions);
        Assert.Null(datasets["members@1"].Module);
        Assert.Null(datasets["audit_entries@1"].Module);
        Assert.Equal(WhatsAppFeature.Key, datasets["whatsapp_chats@1"].Module);
        Assert.Equal("forms", datasets["form_catalogs@1"].Module);
        foreach (var dataset in datasets.Values.Where(dataset => dataset.Id is "members@1" or "audit_entries@1" or "whatsapp_chats@1"
            or "form_catalogs@1"))
        {
            Assert.NotEqual(dataset.Id, ReportTexts.Name(dataset));
            foreach (var key in dataset.Dimensions.Select(item => item.Key).Concat(dataset.Metrics.Select(item => item.Key)))
                Assert.NotEqual(key, ReportTexts.Column(dataset, key));
        }
    }

    [Fact]
    public async Task Members_count_each_person_once_by_role_and_project_the_people()
    {
        var (owner, own, other) = await TwoOrganizationsAsync("Miembros");
        var first = await UserOfAsync(own, await OrganizationJourney.AddNamedMemberAsync(factory, own, "Ana Reporte", Ct));
        var second = await UserOfAsync(own, await OrganizationJourney.AddNamedMemberAsync(factory, own, "Beto Reporte", Ct));
        await OrganizationJourney.AddNamedMemberAsync(factory, other, "Ajena Reporte", Ct);

        var total = await RunAsync(own, Query("members", [], []));
        Assert.Equal(3m, total.Rows.Single()[0]);

        var byRole = await RunAsync(own, Query("members", [], ["role"]));
        Assert.Equal([1m, 2m], byRole.Rows.Select(row => (decimal)row[1]!).Order());
        Assert.Single(byRole.Rows, row => row[0] is null && (decimal)row[1]! == 2m);

        var byPerson = await RunAsync(own, Query("members", [], ["status", "person"]));
        Assert.Equal(3, byPerson.TotalRows);
        Assert.All(byPerson.Rows, row => Assert.Equal("Active", row[0]));
        Assert.Equal(new[] { owner, first, second }.Order(), byPerson.SubjectUserIds.Order());
    }

    [Fact]
    public async Task Audit_entries_count_by_kind_and_people_and_never_name_the_platform_operator()
    {
        var (owner, own, other) = await TwoOrganizationsAsync("Auditoría");
        var entity = "ReportTest" + Guid.NewGuid().ToString("N")[..8];
        var colleague = Guid.NewGuid();
        var operatorId = Guid.NewGuid();
        await SeedAsync(own, context => context.AddRange(
            Entry(own, AuditActorKind.User, owner, entity), Entry(own, AuditActorKind.User, owner, entity),
            Entry(own, AuditActorKind.User, colleague, entity), Entry(own, AuditActorKind.PlatformOperator, operatorId, entity),
            Entry(own, AuditActorKind.System, null, entity)));
        await SeedAsync(other, context => context.Add(Entry(other, AuditActorKind.User, owner, entity)));
        var onlyThese = new ReportFilter("entity_type", ReportFilterOperator.Eq, Value: entity);

        var byKind = await RunAsync(own, Query("audit_entries", [onlyThese], ["actor_kind"], "count", "actors"));
        Assert.Equal([("PlatformOperator", 1m, 0m), ("System", 1m, 0m), ("User", 3m, 2m)],
            byKind.Rows.Select(row => ((string)row[0]!, (decimal)row[1]!, (decimal)row[2]!)).OrderBy(row => row.Item1, StringComparer.Ordinal));

        var byActor = await RunAsync(own, Query("audit_entries", [onlyThese], ["actor"]));
        Assert.Equal(new[] { owner, colleague }.Order(), byActor.SubjectUserIds.Order());
        Assert.DoesNotContain(operatorId, byActor.Rows.Select(row => row[0]));
        Assert.Single(byActor.Rows, row => row[0] is null && (decimal)row[1]! == 2m);
    }

    [Fact]
    public async Task WhatsApp_chats_count_by_inbox_and_assignee()
    {
        var (owner, own, other) = await TwoOrganizationsAsync("Chats");
        var nowUtc = Now;
        var ownChannel = await ChannelAsync(own, nowUtc);
        var otherChannel = await ChannelAsync(other, nowUtc);
        await SeedAsync(own, context =>
        {
            var customer = WhatsAppCustomer.Create(Phone(), nowUtc);
            var customerChat = WhatsAppChat.ForCustomer(ownChannel, Phone(), customer.Id, nowUtc);
            Assert.True(customerChat.Take(owner, nowUtc).IsSuccess);
            var untaken = WhatsAppChat.ForCustomer(ownChannel, Phone(), customer.Id, nowUtc);
            var internalChat = WhatsAppChat.ForMember(ownChannel, Phone(), owner, nowUtc);
            Assert.True(internalChat.Take(owner, nowUtc).IsSuccess);
            context.Add(customer);
            context.AddRange(customerChat, untaken, internalChat);
        });
        await SeedAsync(other, context => context.Add(WhatsAppChat.ForMember(otherChannel, Phone(), owner, nowUtc)));

        var byInbox = await RunAsync(own, Query("whatsapp_chats", [], ["inbox"]));
        Assert.Equal([("Customers", 2m), ("Internal", 1m)],
            byInbox.Rows.Select(row => ((string)row[0]!, (decimal)row[1]!)).OrderBy(row => row.Item1, StringComparer.Ordinal));

        var byAssignee = await RunAsync(own, Query("whatsapp_chats", [], ["assignee"]));
        Assert.Equal([owner], byAssignee.SubjectUserIds);
        Assert.Single(byAssignee.Rows, row => row[0] is Guid id && id == owner && (decimal)row[1]! == 2m);
    }

    [Fact]
    public async Task Form_catalogs_count_by_status_and_add_the_options_of_the_manual_ones()
    {
        var (_, own, other) = await TwoOrganizationsAsync("Catálogos");
        await SeedAsync(own, context =>
        {
            var colors = FormCatalog.CreateManual("Colores", null, FormCatalogValueType.Text);
            var sizes = FormCatalog.CreateManual("Talles", null, FormCatalogValueType.Text);
            sizes.Deactivate();
            context.AddRange(colors, sizes, FormCatalog.CreateMembers("Miembros", null, new FormCatalogFilters(1, [], true, null, null, null)));
            context.AddRange(FormCatalogItem.Create(colors, 0, "R", "Rojo", null, null, true, 0).Value,
                FormCatalogItem.Create(colors, 0, "V", "Verde", null, null, true, 1).Value,
                FormCatalogItem.Create(sizes, 0, "S", "Chico", null, null, true, 0).Value);
        });
        await SeedAsync(other, context => context.Add(FormCatalog.CreateManual("Ajeno", null, FormCatalogValueType.Text)));

        var byStatus = await RunAsync(own, Query("form_catalogs", [], ["status"], "count", "options"));
        Assert.Equal([("Active", 2m, 2m), ("Inactive", 1m, 1m)],
            byStatus.Rows.Select(row => ((string)row[0]!, (decimal)row[1]!, (decimal)row[2]!)).OrderBy(row => row.Item1, StringComparer.Ordinal));

        var manual = await RunAsync(own, Query("form_catalogs",
            [new ReportFilter("source", ReportFilterOperator.Eq, Value: "manual")], [], "count"));
        Assert.Equal(2m, manual.Rows.Single()[0]);
    }

    private static ReportQuery Query(string dataset, IReadOnlyList<ReportFilter> filters, IReadOnlyList<string> groupBy,
        params string[] metrics) =>
        new(dataset, 1, filters, [.. groupBy.Select(key => new ReportGrouping(key))],
            [.. (metrics.Length == 0 ? ["count"] : metrics).Select(key => new ReportMetricSelection(key))], []);

    private async Task<ReportResult> RunAsync(Guid tenantId, ReportQuery query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var result = await services.GetRequiredService<IReportExecutor>().RunAsync(query, 50, Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<(Guid Owner, Guid Own, Guid Other)> TwoOrganizationsAsync(string name)
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        return (owner.UserId, await OrganizationJourney.StageAsync(factory, owner, name + " propia", Ct),
            await OrganizationJourney.StageAsync(factory, owner, name + " ajena", Ct));
    }

    private async Task<Guid> UserOfAsync(Guid tenantId, Guid memberId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.Single(member => member.Id == memberId).UserId!.Value;
    }

    private async Task SeedAsync(Guid tenantId, Action<ApplicationDbContext> seed)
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

    private async Task<Guid> ChannelAsync(Guid tenantId, DateTime nowUtc)
    {
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(tenantId, null, numberId, "waba-" + numberId, Phone(), "Reportes", false, true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        await WhatsAppPrivacyFixture.TransactionAsync(factory.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Test channel", nowUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);
        return channel.Id;
    }

    private static PhoneNumber Phone() => PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;

    private static AuditEntry Entry(Guid tenantId, AuditActorKind kind, Guid? actorId, string entityType) =>
        AuditEntry.Create(tenantId, kind, actorId, AuditAction.Created, entityType, Guid.NewGuid(), "{}", Now);
}
