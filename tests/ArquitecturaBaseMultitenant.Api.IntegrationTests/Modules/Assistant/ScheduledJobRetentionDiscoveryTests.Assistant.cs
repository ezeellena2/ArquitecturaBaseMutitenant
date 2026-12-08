using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Comprobación de descubrimiento previo de <see cref="AssistantRetentionJob"/> (KAN-456).</summary>
public sealed partial class ScheduledJobRetentionDiscoveryTests
{
    static partial void AssertAssistantDiscovery(
        WebApplicationFactory<Program> host,
        TenantEntrySqlProbe probe,
        Guid ownerUserId,
        IReadOnlyList<Guid> businessTenants,
        IReadOnlyList<Guid> personalTenants,
        DateTime nowUtc,
        List<Func<Task>> checks)
    {
        checks.Add(async () =>
        {
            _ = businessTenants;

            probe.Arm();
            await RunJobAsync<AssistantRetentionJob>(host);
            var idle = probe.Disarm();
            Assert.Empty(idle.EnteredTenants);
            Assert.Contains(
                idle.Commands,
                sql => sql.Contains("list_assistant_tenants_with_due_retention", StringComparison.Ordinal));

            var duePersonalTenant = personalTenants[3];
            Guid expiredConversationId = Guid.Empty;
            await using (var scope = host.Services.CreateAsyncScope())
            {
                using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(duePersonalTenant);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(__ =>
                {
                    var conversation = AssistantConversation.Create(ownerUserId, Access.Consumer, nowUtc.AddDays(-35));
                    expiredConversationId = conversation.Id;
                    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Add(conversation);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }

            probe.Arm();
            await RunJobAsync<AssistantRetentionJob>(host);
            var single = probe.Disarm();
            Assert.Equal([duePersonalTenant], single.EnteredTenants);

            await using (var verifyScope = host.Services.CreateAsyncScope())
            {
                using var _ = verifyScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(duePersonalTenant);
                var stillExists = await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                    .Set<AssistantConversation>()
                    .AsNoTracking()
                    .AnyAsync(row => row.Id == expiredConversationId, Ct);
                Assert.False(stillExists);
            }
        });
    }
}
