using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

public sealed partial class ScheduledJobRetentionDiscoveryTests
{
    [Fact]
    public async Task One_round_reaches_a_single_due_document_even_with_fifty_thousand_before_it()
    {
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var probe = new TenantEntrySqlProbe();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => Probe(services, probe)));
        var (_, businesses, _) = await SeedFiftyBusinessAndFifteenPersonalScopesAsync(host.Services);
        var services = host.Services;
        await using var scope = services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<FormDocumentRetentionJob>();
        probe.Arm();
        Assert.True(await job.DrainAsync(TimeSpan.Zero, Ct));
        Assert.Empty(probe.Disarm().EnteredTenants);
        var sorted = businesses.Order().ToArray();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await SeedAsync(sorted[0], 50000, nowUtc.AddDays(-2));
        await SeedAsync(sorted[1], 1, nowUtc.AddHours(-1));
        await SeedAsync(sorted[2], 1, nowUtc.AddDays(1));
        await using (var read = services.CreateAsyncScope())
        {
            using var tenant = read.ServiceProvider.GetRequiredService<ITenantScope>().Enter(sorted[1], TenantKind.Business);
            var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.OpenConnectionAsync(Ct);
            await using var plan = db.Database.GetDbConnection().CreateCommand();
            plan.CommandText = """
                EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)
                SELECT "Id" FROM tenant."FormDocuments" WHERE "TenantId" = @id AND "RecordId" IS NULL AND "State" = 'Proposed'
                    AND "ExpiresAtUtc" <= @cut ORDER BY "ExpiresAtUtc", "Id" LIMIT 100
                """;
            plan.Parameters.Add(new Npgsql.NpgsqlParameter("id", sorted[1]));
            plan.Parameters.Add(new Npgsql.NpgsqlParameter("cut", nowUtc));
            Assert.Contains("IX_FormDocuments_Tenant_DueProposals",
                Assert.IsType<string>(await plan.ExecuteScalarAsync(Ct)), StringComparison.Ordinal);
        }
        probe.Arm();
        var partial = await job.CleanAsync(TimeSpan.Zero, Ct);
        Assert.Equal(JobRunOutcome.Partial, partial.Outcome);
        Assert.Equal(JobRunReason.TimeBudgetExhausted, partial.Reason);
        Assert.True(partial.HasPendingWork);
        var snapshot = probe.Disarm();
        Assert.Equal(sorted.Take(2), snapshot.EnteredTenants.Distinct().Order());
        Assert.Single(snapshot.Commands, sql => sql.Contains("list_organizations_with_due_form_documents", StringComparison.Ordinal));
        Assert.Equal(100, await DiscardedAsync(services, sorted[0]));
        Assert.Equal(1, await DiscardedAsync(services, sorted[1]));
        Assert.False(await job.DrainAsync(TimeSpan.Zero, Ct));
        Assert.Equal(200, await DiscardedAsync(services, sorted[0]));
        Assert.Equal(1, await DiscardedAsync(services, sorted[1]));

        Task SeedAsync(Guid id, int size, DateTime expiry) => SeedProposalsAsync(services, id, size, expiry);
    }

    [Fact]
    public async Task An_exhausted_budget_reports_only_work_still_due_after_the_last_batch()
    {
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var probe = new TenantEntrySqlProbe();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => Probe(services, probe)));
        var services = host.Services;
        var (_, businesses, _) = await SeedFiftyBusinessAndFifteenPersonalScopesAsync(services);
        await using var scope = services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<FormDocumentRetentionJob>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await SeedProposalsAsync(services, businesses[0], 101, nowUtc.AddHours(-1));
        await SeedProposalsAsync(services, businesses[1], 1, nowUtc.AddDays(1));
        Assert.False(await job.DrainAsync(TimeSpan.Zero, Ct));

        probe.Arm();
        var complete = await job.DrainAsync(TimeSpan.Zero, Ct);
        var snapshot = probe.Disarm();
        Assert.Equal([businesses[0]], snapshot.EnteredTenants);
        Assert.Single(snapshot.Commands, sql => sql.Contains("list_organizations_with_due_form_documents", StringComparison.Ordinal));
        Assert.Equal(101, await DiscardedAsync(services, businesses[0]));
        Assert.True(complete);

        // El descarte también puede vencer en esta pasada y quedar pendiente de borrado.
        await SeedProposalsAsync(services, businesses[0], 1, nowUtc.AddDays(-FormDocumentLimits.Defaults.DiscardedRetentionDays - 1));
        Assert.False(await job.DrainAsync(TimeSpan.Zero, Ct));
    }

    private static async Task<int> DiscardedAsync(IServiceProvider services, Guid id)
    {
        await using var read = services.CreateAsyncScope();
        using var tenant = read.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id, TenantKind.Business);
        return await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormDocument>()
            .CountAsync(row => row.State == FormDocumentState.Discarded, Ct);
    }

    private static async Task SeedProposalsAsync(IServiceProvider services, Guid id, int size, DateTime expiry)
    {
        await using var seed = services.CreateAsyncScope();
        using var tenant = seed.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id, TenantKind.Business);
        var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var writer = seed.ServiceProvider.GetRequiredService<StoredFileWriter>();
        var file = await seed.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            Task.FromResult(Result.Success(writer.Add(new VerifiedFile("whatsapp:chat", Guid.NewGuid().ToString("N"), null,
                "doc.pdf", FileMediaTypes.Pdf, 10, new string('a', TextLimits.FileSha256), null, null, id)).Id)), CommitPolicy.OnSuccess, Ct);
        Assert.Equal(size, await db.Database.ExecuteSqlAsync($"""
            INSERT INTO tenant."FormDocuments" ("TenantId","Id","SourceMessageId","ConversationId","FileId","Inbox","State",
                "ReceivedAtUtc","LastChangedAtUtc","ExpiresAtUtc","IsSpreadsheetContainer")
            SELECT {id}, gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), {file.Value}, 'Internal','Proposed',
                {expiry.AddDays(-90)}, {expiry.AddDays(-90)}, {expiry}, false FROM generate_series(1, {size})
            """, Ct));
    }
}
