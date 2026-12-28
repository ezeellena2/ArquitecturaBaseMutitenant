using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El mes personal sigue contando cuando el módulo deja de estar disponible para la organización.</summary>
public sealed partial class PlatformStuckWorkTests
{
    [Fact]
    public async Task A_disabled_module_hides_only_business_alerts_and_reenabling_it_restores_them_until_enqueued()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var tenant = Tenant.CreateBusiness("Demo", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var feature = TenantFeature.Create(tenant.Id, AssistantFeature.Key, false, TenantFeatureSource.Manual, null).Value;
        var business = AssistantBudgetMonth.Create(tenant.Id, DateOnly.FromDateTime(start), "UTC", start, start.AddMonths(1));
        var personal = AssistantBudgetMonth.CreatePersonal(DateOnly.FromDateTime(start), start, start.AddMonths(1));
        var amount = new Money(100m, CurrencyCode.Create("USD").Value);
        var first = AssistantBudgetAlert.Create(tenant.Id, business.Id, AssistantKeyFunding.OwnKey, 100, amount, amount);
        var second = AssistantBudgetAlert.CreatePersonal(personal.Id, 100, amount, amount);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await SaveAsync(services, db => db.AddRange(tenant, feature, business, personal, first, second,
            SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenant.Id, "Desactivar el Asistente", now)));
        var onlyPersonal = Function(await SummaryAsync(client), "assistant.budget");
        Assert.Equal(1, onlyPersonal.Items);
        Assert.Null(onlyPersonal.SinceUtc);
        await SaveAsync(services, db =>
        {
            Assert.True(feature.Update(true, TenantFeatureSource.Manual, null).IsSuccess);
            db.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenant.Id, "Reactivar el Asistente", now));
        });
        var both = Function(await SummaryAsync(client), "assistant.budget");
        Assert.Equal(2, both.Items);
        Assert.Equal(1, both.Organizations);
        Assert.Equal(WorkState.Late, both.State);
        await SaveAsync(services, _ =>
        {
            first.MarkEnqueued(now);
            second.Close(now);
        });
        Assert.Equal(WorkState.UpToDate, Function(await SummaryAsync(client), "assistant.budget").State);
    }
}
