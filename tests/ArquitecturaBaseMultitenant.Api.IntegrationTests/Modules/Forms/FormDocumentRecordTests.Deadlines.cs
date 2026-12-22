using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormDocumentRecordTests
{
    [Fact]
    public async Task Reopen_rechecks_records_permission_after_waiting()
    {
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(Factory, "Reapertura y permiso");
        using var owner = browser;
        await FormsTestData.EnableAsync(Factory, tenantId, "whatsapp");
        using var reviewer = await FormsTestData.MemberAsync(Factory, tenantId, Permissions.Forms.RecordsRead, Permissions.WhatsApp.Internal);
        var document = await SeedDocumentAsync(tenantId, ownerId, await SeedFormAsync(tenantId, ownerId), 'a', "Original", null);
        var route = $"{DocumentCollection}/{document.Id:D}";
        using var discarded = await reviewer.PostAsJsonAsync($"{route}/discard", new { document.Version }, Ct);
        Assert.True(discarded.IsSuccessStatusCode, await discarded.Content.ReadAsStringAsync(Ct));
        var version = (await discarded.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();

        using var scope = Factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var role = await db.Roles.AsNoTracking().SingleAsync(row => !row.IsSystemRole, Ct);
        using var response = await WhileDocumentLockedAsync(tenantId, document.Id,
            () => reviewer.PostAsJsonAsync($"{route}/reopen", new { version }, Ct), async () =>
            {
                using var updated = await owner.PutAsJsonAsync($"/api/roles/{role.Id:D}", new
                {
                    role.Name,
                    scope = nameof(RoleScope.Organization),
                    permissions = new[] { Permissions.WhatsApp.Internal },
                    role.Version,
                }, Ct);
                Assert.True(updated.IsSuccessStatusCode, await updated.Content.ReadAsStringAsync(Ct));
            });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var row = await db.Set<FormDocument>().AsNoTracking().SingleAsync(item => item.Id == document.Id, Ct);
        Assert.Equal((FormDocumentState.Discarded, version), (row.State, row.Version));
        Assert.Single(await db.Set<AuditEntry>().Where(item => item.EntityId == document.Id).ToListAsync(Ct));
    }

    [Fact]
    public async Task Expiry_while_record_waits_blocks_confirmation()
    {
        var clock = new FakeTimeProvider(Factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess());
        }));
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(Factory, host, "Confirmación vencida");
        using var owner = browser;
        var document = await SeedDocumentAsync(tenantId, ownerId, await SeedFormAsync(tenantId, ownerId), 'b', "Original", null,
            receivedUtc: clock.GetUtcNow().UtcDateTime.AddDays(-FormDocumentLimits.Defaults.ProposedExpiryDays).AddMinutes(1));
        using var response = await WhileDocumentLockedAsync(tenantId, document.Id,
            () => FormsTestData.PostIdempotentAsync(owner, Route(document), new { document.Version }), () =>
            {
                clock.SetUtcNow(new DateTimeOffset(document.ExpiresAtUtc!.Value));
                return Task.CompletedTask;
            });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(FormDocumentErrors.AlreadyResolved.Code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        using var scope = Factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<FormRecord>().AnyAsync(item => item.SourceDocumentId == document.Id, Ct));
    }

    [Fact]
    public async Task Expired_reopening_audits_effective_previous_state()
    {
        var clock = new FakeTimeProvider(Factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess());
        }));
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(Factory, host, "Reapertura auditada");
        using var owner = browser;
        var document = await SeedDocumentAsync(tenantId, ownerId, await SeedFormAsync(tenantId, ownerId), 'c', "Original", null,
            receivedUtc: clock.GetUtcNow().UtcDateTime.AddDays(-FormDocumentLimits.Defaults.ProposedExpiryDays).AddMinutes(1));
        clock.SetUtcNow(new DateTimeOffset(document.ExpiresAtUtc!.Value));
        using var response = await owner.PostAsJsonAsync($"{DocumentCollection}/{document.Id:D}/reopen", new { document.Version }, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        using var scope = Factory.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entry = await db.Set<AuditEntry>().SingleAsync(item => item.EntityId == document.Id, Ct);
        Assert.Equal(ownerId, entry.ActorId);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(nameof(FormDocumentState.Discarded), changes.RootElement.GetProperty("PreviousState").GetString());
        Assert.Equal(nameof(FormDocumentDiscardReason.Expired), changes.RootElement.GetProperty("PreviousDiscardReason").GetString());
        Assert.Equal(nameof(FormDocumentState.Proposed), changes.RootElement.GetProperty("State").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retention_rechecks_limits_after_waiting(bool discard)
    {
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(Factory, "Retención concurrente");
        using var owner = browser;
        var document = await SeedDocumentAsync(tenantId, ownerId, await SeedFormAsync(tenantId, ownerId), 'd', "Original", null);
        var nowUtc = document.ReceivedAtUtc.AddDays(6);
        using var scope = Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var settings = FormOrganizationSettings.Create();
        var transaction = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await transaction.ExecuteInTransactionAsync(async ct =>
        {
            db.Add(settings);
            var row = await db.Set<FormDocument>().SingleAsync(item => item.Id == document.Id, ct);
            if (discard) Assert.True(row.Discard(document.ReceivedAtUtc).IsSuccess);
            return SetLimits(5);
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        using var worker = Factory.Services.CreateScope();
        using var lane = worker.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var processor = worker.ServiceProvider.GetRequiredService<IFormDocumentRetentionService>();
        var result = await WhileDocumentLockedAsync(tenantId, document.Id, () => processor.ProcessBatchAsync(nowUtc, Ct), async () =>
        {
            var saved = await transaction.ExecuteInTransactionAsync(_ => Task.FromResult(SetLimits(10)), CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        });
        Assert.Equal(0, result.Value);
        var row = await db.Set<FormDocument>().AsNoTracking().SingleAsync(item => item.Id == document.Id, Ct);
        Assert.Equal(discard ? FormDocumentState.Discarded : FormDocumentState.Proposed, row.State);
        Assert.True(await db.Set<StoredFileLink>().AnyAsync(item => item.ResourceId == document.Id, Ct));

        var cutoff = nowUtc.AddDays(4);
        Assert.Equal(1, (await processor.ProcessBatchAsync(cutoff, Ct)).Value);
        var remaining = await db.Set<FormDocument>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == document.Id, Ct);
        if (discard) Assert.Null(remaining);
        else
        {
            Assert.NotNull(remaining);
            Assert.Equal(FormDocumentDiscardReason.Expired, remaining.DiscardReason);
            Assert.Equal(10, remaining.DiscardedExpiryDays);
        }
        Assert.Equal(!discard, await db.Set<StoredFileLink>().AnyAsync(item => item.ResourceId == document.Id, Ct));

        Result SetLimits(int days) => settings.UpdateDocumentLimits(
            FormDocumentLimits.Defaults with { ProposedExpiryDays = days, DiscardedRetentionDays = days }, FormDocumentLimits.Maximums);
    }

    private async Task<T> WhileDocumentLockedAsync<T>(Guid tenantId, Guid documentId, Func<Task<T>> action, Func<Task> change)
    {
        using var scope = Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var pending = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            Assert.NotNull(await services.GetRequiredService<IFormDocumentRepository>().GetForUpdateAsync(documentId, ct));
            var pid = await db.Database.SqlQuery<int>($"""SELECT pg_backend_pid() AS "Value" """).SingleAsync(ct);
            var request = action();
            var waited = Stopwatch.StartNew();
            while (!request.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(15))
            {
                using var observer = Factory.Services.CreateScope();
                if (await observer.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<int>(
                    $"""SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE datname = current_database() AND {pid} = ANY(pg_blocking_pids(pid))""")
                    .SingleAsync(ct) > 0)
                {
                    await change();
                    return Result.Success(request);
                }
                await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
            }
            throw new InvalidOperationException("The request did not wait for the locked document.");
        }, CommitPolicy.OnSuccess, Ct);
        return await pending.Value;
    }
}
