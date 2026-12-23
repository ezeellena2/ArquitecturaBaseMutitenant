using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ManualJobsGroup.Name)]
public sealed class FormDocumentRetentionTests(ManualJobsFixture fixture)
{
    [Fact]
    public async Task Current_retention_expires_and_deletes_only_due_rows_and_preserves_a_shared_original()
    {
        var ct = TestContext.Current.CancellationToken;
        var today = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var received = today.AddDays(-9);
        var clock = new FakeTimeProvider(new DateTimeOffset(today));
        var organization = Tenant.CreateBusiness("Retención de documentos", requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        var sender = Guid.NewGuid();
        var notices = new List<(LiveNoticeAddress Address, LiveNotice Notice)>();
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)).AddScoped<ILiveNoticeOutbox>(scope => new CommittedNotices(scope.GetRequiredService<IAfterCommit>(), notices))));

        await using var scoped = host.Services.CreateAsyncScope();
        var services = scoped.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var transactions = services.GetRequiredService<IUnitOfWork>();
        var files = services.GetRequiredService<StoredFileWriter>();
        var repository = services.GetRequiredService<IFormDocumentRepository>();
        var file = await transactions.ExecuteInTransactionAsync(_ =>
        {
            db.Tenants.Add(organization);
            var settings = FormOrganizationSettings.Create();
            Assert.True(settings.UpdateDocumentLimits(FormDocumentLimits.Defaults with
            {
                ProposedExpiryDays = 5,
                DiscardedRetentionDays = 5,
            }, FormDocumentLimits.Maximums).IsSuccess);
            services.GetRequiredService<IFormSettingsRepository>().Add(settings);
            return Task.FromResult(Result.Success(files.Add(new VerifiedFile("whatsapp:chat", Guid.NewGuid().ToString("N"),
                null, "origen.pdf", FileMediaTypes.Pdf, 10, new string('a', TextLimits.FileSha256), null, null, organization.Id)).Id));
        }, CommitPolicy.OnSuccess, ct);

        var proposed = FormDocument.Receive(file.Value, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, sender, null, received);
        var discarded = FormDocument.Receive(file.Value, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, sender, null, received);
        await transactions.ExecuteInTransactionAsync(async token =>
        {
            foreach (var document in new[] { proposed, discarded })
            {
                Assert.True(await files.TryRetainAsync(document.FileId, FormDocument.FileUse, document.Id, token));
                repository.Add(document);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        await transactions.ExecuteInTransactionAsync(async token =>
        {
            Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."FormDocuments" SET "State" = 'Proposed', "ExpiresAtUtc" = {received.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays)}
                WHERE "TenantId" = {organization.Id} AND "Id" = {proposed.Id}
                """, token));
            Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""
                UPDATE tenant."FormDocuments" SET "State" = 'Discarded', "DiscardReason" = 'Manual', "DeleteAtUtc" = {received.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays - 1)}
                WHERE "TenantId" = {organization.Id} AND "Id" = {discarded.Id}
                """, token));
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        await using (var listing = fixture.Factory.Services.CreateAsyncScope())
            Assert.Contains(organization.Id, await listing.ServiceProvider.GetRequiredService<IFormDocumentRetentionRepository>()
                .ListDueTenantIdsAsync(today, ct));

        // El trabajo entra en un alcance nuevo, sin las entidades rastreadas antes de los UPDATE de la preparación.
        await using var worker = host.Services.CreateAsyncScope();
        var workerServices = worker.ServiceProvider;
        using var workerTenant = workerServices.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var workerDb = workerServices.GetRequiredService<ApplicationDbContext>();
        var processor = workerServices.GetRequiredService<IFormDocumentRetentionService>();
        var reader = workerServices.GetRequiredService<IFormDocumentReader>();
        var download = workerServices.GetRequiredService<IFormDocumentFileReader>();
        var filter = new FormDocumentQuery(new FormDocumentSearchRequest { States = [FormDocumentState.Discarded] },
            [], [], null, null, [], false, false);
        Assert.Equal(1, (await reader.CountAsync(filter, ct)).Total);
        var effective = Assert.Single((await reader.SearchAsync(filter, ct)).Items);
        Assert.Equal(FormDocumentState.Discarded, effective.State);
        Assert.Equal(today.AddDays(1), effective.DeleteAtUtc);
        Assert.Equal(FormDocumentDiscardReason.Expired, (await reader.FindAsync(proposed.Id, false, ct))!.Row.DiscardReason);
        Assert.Null(await reader.FindAsync(discarded.Id, false, ct));
        Assert.False(await download.ExistsAsync(discarded.Id, file.Value, ct));
        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        Assert.True(await download.ExistsAsync(proposed.Id, file.Value, ct));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(await download.ExistsAsync(proposed.Id, file.Value, ct));
        Assert.Null(await reader.FindFileIdAsync(proposed.Id, ct));
        Assert.Equal(0, (await reader.CountAsync(filter, ct)).Total);
        var result = await processor.ProcessBatchAsync(today, ct);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
        var remaining = await workerDb.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == proposed.Id, ct);
        Assert.Equal(FormDocumentDiscardReason.Expired, remaining.DiscardReason);
        Assert.Equal(5, remaining.DiscardedExpiryDays);
        Assert.Equal(today.AddDays(1), remaining.UnclassifiedDeletionUtc(5));
        Assert.Equal(FormDocumentState.Discarded, remaining.State);
        Assert.False(await workerDb.Set<FormDocument>().AnyAsync(row => row.Id == discarded.Id, ct));
        Assert.False(await workerDb.Set<StoredFileLink>().AnyAsync(row => row.ResourceId == discarded.Id, ct));
        Assert.True(await workerDb.Set<StoredFileLink>().AnyAsync(row => row.ResourceId == proposed.Id, ct));
        var original = await workerDb.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Id == file.Value, ct);
        Assert.Null(original.PrimaryReleasedAtUtc);
        Assert.Null(original.ReleasedAtUtc);

        var expected = (LiveNoticeAddress.Tenant(organization.Id), new LiveNotice(LiveNoticeKind.FormDocumentChanged, organization.Id));
        Assert.Equal(expected, Assert.Single(notices));
        var unchanged = await processor.ProcessBatchAsync(today, ct);
        Assert.True(unchanged.IsSuccess);
        Assert.Equal(0, unchanged.Value);
        Assert.Equal(1, (await processor.ProcessBatchAsync(today.AddDays(1), ct)).Value);
        Assert.False(await workerDb.Set<StoredFileLink>().AnyAsync(row => row.ResourceId == proposed.Id, ct));
        Assert.Equal(2, notices.Count);
    }

    private sealed class CommittedNotices(IAfterCommit afterCommit, List<(LiveNoticeAddress Address, LiveNotice Notice)> items) : ILiveNoticeOutbox
    {
        public void Add(LiveNoticeAddress address, LiveNotice notice) => afterCommit.Add(() => items.Add((address, notice)));
    }
}
