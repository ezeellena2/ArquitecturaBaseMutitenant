using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

[Collection(ApiTestGroup.Name)]
public sealed class IntegrationFeedbackTests(ApiFactory factory)
{
    private const string Path = "/api/organization/integrations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Comments_are_private_and_expiry_drops_only_the_due_rows_from_the_selected_organization()
    {
        using var first = CreateClient();
        using var second = CreateClient();
        var one = await CreateCredentialAsync(first, "Comentarios propios");
        var two = await CreateCredentialAsync(second, "Comentarios ajenos");
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await SeedCommentAsync(one, "<b>Resultado previo</b>", nowUtc.AddDays(-91));
        await SeedCommentAsync(one, "<b>Texto sin formato</b>", nowUtc.AddDays(-1));
        await SeedCommentAsync(two, "Otro alcance", nowUtc.AddDays(-91));

        using var visible = await first.GetFromJsonAsync<JsonDocument>($"{Path}/{one.Credential:D}/feedback", Ct);
        var items = visible!.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal("<b>Texto sin formato</b>", items[0].GetProperty("detail").GetString());
        using var foreign = await first.GetAsync($"{Path}/{two.Credential:D}/feedback", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        await using var global = factory.Services.CreateAsyncScope();
        var maintenance = global.ServiceProvider.GetRequiredService<IIntegrationFeedbackRetentionService>();
        var due = await maintenance.ListOrganizationIdsAsync(Ct);
        Assert.Contains(one.Tenant, due);
        Assert.Contains(two.Tenant, due);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(one.Tenant);
            var purged = await services.GetRequiredService<IIntegrationFeedbackRetentionService>().PurgeExpiredAsync(1000, Ct);
            Assert.Equal(1, purged.Value);
            var context = services.GetRequiredService<ApplicationDbContext>();
            Assert.False(await context.Set<AuditEntry>().AnyAsync(row => row.EntityType == nameof(IntegrationFeedback), Ct));
        }

        due = await maintenance.ListOrganizationIdsAsync(Ct);
        Assert.DoesNotContain(one.Tenant, due);
        Assert.Contains(two.Tenant, due);
        using var remaining = await first.GetFromJsonAsync<JsonDocument>($"{Path}/{one.Credential:D}/feedback", Ct);
        var row = Assert.Single(remaining!.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("<b>Texto sin formato</b>", row.GetProperty("detail").GetString());
    }

    /// <summary>
    /// La pasada diaria entera: sigue con otra tanda mientras la anterior salga completa, y entra también donde el módulo está apagado.
    /// </summary>
    [Fact]
    public async Task The_daily_pass_drains_every_expired_comment_also_where_the_module_is_off()
    {
        using var first = CreateClient();
        using var second = CreateClient();
        var many = await CreateCredentialAsync(first, "Más de una tanda");
        var off = await CreateCredentialAsync(second, "Módulo apagado");
        await TurnOffAsync(off.Tenant);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await SeedCommentAsync(many, "Vencido", nowUtc.AddDays(-91), count: 1001);
        await SeedCommentAsync(many, "Vigente", nowUtc.AddDays(-89));
        await SeedCommentAsync(off, "Vencido", nowUtc.AddDays(-91));
        await SeedCommentAsync(off, "Vigente", nowUtc.AddDays(-89));

        await factory.Services.GetRequiredService<IntegrationFeedbackRetentionJob>().RunAsync(Ct);

        Assert.Equal(["Vigente"], await CommentsAsync(many.Tenant));
        Assert.Equal(["Vigente"], await CommentsAsync(off.Tenant));
    }

    private async Task<string[]> CommentsAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IntegrationFeedback>().AsNoTracking()
            .Select(row => row.Detail).ToArrayAsync(Ct);
    }

    private HttpClient CreateClient() =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<(Guid Tenant, Guid Credential)> CreateCredentialAsync(HttpClient client, string name)
    {
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, name, Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "Habilitación en la prueba",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        using var created = await AccountJourney.PostAsync(client, Path,
            new { name, roles = Array.Empty<object>(), expiresInDays = 90 }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var response = await created.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        return (tenantId, response!.RootElement.GetProperty("id").GetGuid());
    }

    private async Task TurnOffAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var feature = await services.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .SingleAsync(row => row.TenantId == tenantId && row.FeatureKey == IntegrationsFeature.Key, ct);
            Assert.True(feature.Update(false, feature.Source, null).IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Apagado en la prueba",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task SeedCommentAsync((Guid Tenant, Guid Credential) owner, string text, DateTime createdAtUtc, int count = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(owner.Tenant);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Set<IntegrationFeedback>().AddRange(Enumerable.Range(0, count).Select(_ =>
                IntegrationFeedback.Create(owner.Credential, IntegrationFeedbackKind.Missing, "org_users_v1", text,
                    null, createdAtUtc)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }
}
