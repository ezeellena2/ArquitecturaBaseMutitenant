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

    /// <summary>
    /// La limpieza pasa una vez por día: hasta entonces lo vencido sigue en la base, sin que nadie pueda abrirlo. Quien manda de nuevo
    /// el mismo archivo, o la misma fila de una planilla, no puede recibir que está repetido con algo que ya no existe para nadie.
    /// </summary>
    [Fact]
    public async Task An_expired_document_waiting_for_the_daily_run_never_makes_another_one_a_repeat()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(new DateTimeOffset(now));
        var organization = Tenant.CreateBusiness("Repetidos vencidos", requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
        await using var scoped = host.Services.CreateAsyncScope();
        var services = scoped.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var transactions = services.GetRequiredService<IUnitOfWork>();
        var repository = services.GetRequiredService<IFormDocumentRepository>();
        var definition = FormDefinition.Create("Pago", "PAG", FormAudience.Both, "Enviar",
            [new(null, FormQuestionType.ShortText, "Cliente", null, false, 80, null, null, null, null, null, [])], []).Value;
        var version = FormVersion.Seal(definition, 1, Guid.NewGuid(), now).Value;
        var file = await transactions.ExecuteInTransactionAsync(_ =>
        {
            db.Tenants.Add(organization);
            db.AddRange(definition, version);
            return Task.FromResult(Result.Success(services.GetRequiredService<StoredFileWriter>().Add(new VerifiedFile("whatsapp:chat",
                Guid.NewGuid().ToString("N"), null, "origen.pdf", FileMediaTypes.Pdf, 10, new string('a', TextLimits.FileSha256), null, null, organization.Id)).Id));
        }, CommitPolicy.OnSuccess, ct);

        var limits = FormDocumentLimits.Defaults;
        var sender = Guid.NewGuid();
        var hidden = await AddAsync('1', FormDocumentState.Discarded, deleteAtUtc: now);
        var visible = await AddAsync('2', FormDocumentState.Discarded, deleteAtUtc: now.AddSeconds(1));
        var forgotten = await AddAsync('3', FormDocumentState.Proposed, expiresAtUtc: now.AddDays(-limits.DiscardedRetentionDays));
        var expiredProposal = await AddAsync('4', FormDocumentState.Proposed, expiresAtUtc: now.AddDays(-limits.DiscardedRetentionDays).AddSeconds(1));

        Assert.Null(await repository.FindDuplicateAsync(Guid.NewGuid(), null, Mark('1'), ct));
        Assert.Equal(visible, await repository.FindDuplicateAsync(Guid.NewGuid(), null, Mark('2'), ct));
        Assert.Null(await repository.FindDuplicateAsync(Guid.NewGuid(), null, Mark('3'), ct));
        Assert.Equal(expiredProposal, await repository.FindDuplicateAsync(Guid.NewGuid(), null, Mark('4'), ct));
        var signatures = await repository.ListSignaturesAsync(definition.Id, null, Guid.NewGuid(), [.. "1234".Select(Mark)], ct);
        Assert.Equal([visible, expiredProposal], signatures.OrderBy(row => row.Key, StringComparer.Ordinal).Select(row => row.Value));
        // De una propuesta vencida no se le dice a quien la mandó que todavía tiene que completarla.
        var waiting = await AddAsync('5', FormDocumentState.Proposed, expiresAtUtc: now.AddSeconds(1));
        Assert.Equal(FormDocumentState.Proposed, (await repository.FindOwnDuplicateNoticeAsync(waiting, sender, null, ct))?.State);
        Assert.Equal(FormDocumentState.Discarded, (await repository.FindOwnDuplicateNoticeAsync(expiredProposal, sender, null, ct))?.State);
        Assert.Equal(4, await db.Set<FormDocument>().CountAsync(row => new[] { hidden, visible, forgotten, expiredProposal }.Contains(row.Id), ct));

        static string Mark(char digit) => new(digit, TextLimits.FileSha256);

        async Task<Guid> AddAsync(char mark, FormDocumentState state, DateTime? expiresAtUtc = null, DateTime? deleteAtUtc = null)
        {
            var document = FormDocument.Receive(file.Value, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, sender, null, now.AddDays(-60));
            Assert.True((await transactions.ExecuteInTransactionAsync(_ =>
            {
                repository.Add(document);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct)).IsSuccess);
            Assert.True((await transactions.ExecuteInTransactionAsync(async token =>
            {
                Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""
                    UPDATE tenant."FormDocuments" SET "State" = {state.ToString()}, "ExpiresAtUtc" = {expiresAtUtc}, "DeleteAtUtc" = {deleteAtUtc},
                        "Sha256" = {Mark(mark)}, "DuplicateSignature" = {Mark(mark)}, "DefinitionId" = {definition.Id}, "VersionId" = {version.Id}
                    WHERE "TenantId" = {organization.Id} AND "Id" = {document.Id}
                    """, token));
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct)).IsSuccess);
            return document.Id;
        }
    }

    private sealed class CommittedNotices(IAfterCommit afterCommit, List<(LiveNoticeAddress Address, LiveNotice Notice)> items) : ILiveNoticeOutbox
    {
        public void Add(LiveNoticeAddress address, LiveNotice notice) => afterCommit.Add(() => items.Add((address, notice)));
    }
}
