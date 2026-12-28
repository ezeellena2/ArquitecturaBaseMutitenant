using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Capture_adopts_files_once_and_discards_new_objects_when_replaying()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var first = await StageFileAsync(tenantId, fieldId, 0);
        capture = capture with { Files = [first] };

        var saved = await CaptureInScopeAsync(tenantId, capture);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        Assert.Equal(1, saved.Value.Number);
        await AssertFileStateAsync(first.File, exists: true, unconfirmed: false);

        var other = await StageFileAsync(tenantId, fieldId, 0);
        var replay = await CaptureInScopeAsync(tenantId, capture with { Files = [other] });
        Assert.True(replay.IsSuccess, replay.IsFailure ? replay.Error.Code : null);
        Assert.Equal(saved.Value.RecordId, replay.Value.RecordId);
        Assert.Equal(saved.Value.Number, replay.Value.Number);
        await AssertFileStateAsync(other.File, exists: false, unconfirmed: false);
        await AssertFileStateAsync(first.File, exists: true, unconfirmed: false);

        var fingerprint = new StructuredRecordFileFingerprint(fieldId, 0, first.File.Sha256, first.File.FileName);
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var sink = scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>();
        var restored = await sink.TryReplayAsync(capture with { Files = [] }, [fingerprint], Ct);
        Assert.True(restored.IsSuccess);
        Assert.Equal(saved.Value.RecordId, Assert.IsType<StructuredRecordReceipt>(restored.Value).RecordId);
        var changed = await sink.TryReplayAsync(capture with { Files = [] }, [fingerprint with { FileName = "otra.png" }], Ct);
        Assert.Equal(FormRecordErrors.ReplayConflictCode, changed.Error.Code);
    }

    [Fact]
    public async Task Invalid_file_position_rolls_back_record_number_and_discards_the_staged_objects()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var malformed = await StageFileAsync(tenantId, fieldId, 1);
        var rejected = await CaptureInScopeAsync(tenantId, capture with { Files = [malformed] });
        Assert.True(rejected.IsFailure);
        await AssertFileStateAsync(malformed.File, exists: false, unconfirmed: false);

        var valid = await StageFileAsync(tenantId, fieldId, 0);
        var saved = await CaptureInScopeAsync(tenantId, capture with { Files = [valid] });
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        Assert.Equal(1, saved.Value.Number);
    }

    [Fact]
    public async Task Failure_to_confirm_the_journal_preserves_the_committed_response_and_its_files()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var staged = await StageFileAsync(tenantId, fieldId, 0);
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IFileIntake, InterruptedConfirmationIntake>())));

        var captured = await CaptureInScopeAsync(tenantId, capture with { Files = [staged] }, host.Services);
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        await AssertFileStateAsync(staged.File, exists: true, unconfirmed: true);

        var duplicate = await StageFileAsync(tenantId, fieldId, 0);
        var replay = await CaptureInScopeAsync(tenantId, capture with { Files = [duplicate] });
        Assert.True(replay.IsSuccess);
        Assert.Equal(captured.Value.RecordId, replay.Value.RecordId);
        await AssertFileStateAsync(duplicate.File, exists: false, unconfirmed: false);
        await AssertFileStateAsync(staged.File, exists: true, unconfirmed: true);

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await scope.ServiceProvider.GetRequiredService<IFileIntake>().ConfirmAsync(staged.File, Ct);
    }

    [Fact]
    public async Task File_links_are_private_and_reject_references_to_another_organizations_file()
    {
        var (tenantA, captureA, fieldA) = await CreateFileCaptureAsync();
        var (tenantB, captureB, fieldB) = await CreateFileCaptureAsync();
        var fileA = await StageFileAsync(tenantA, fieldA, 0);
        var fileB = await StageFileAsync(tenantB, fieldB, 0);
        var a = await CaptureInScopeAsync(tenantA, captureA with { Files = [fileA] });
        var b = await CaptureInScopeAsync(tenantB, captureB with { Files = [fileB] });
        Assert.True(a.IsSuccess);
        Assert.True(b.IsSuccess);

        await using var scopeB = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantB, Ct);
        await using var find = new NpgsqlCommand("""SELECT "FileId" FROM tenant."FormRecordFiles" WHERE "RecordId" = @record""", scopeB);
        find.Parameters.AddWithValue("record", b.Value.RecordId);
        var foreignFileId = Assert.IsType<Guid>(await find.ExecuteScalarAsync(Ct));
        find.Parameters["record"].Value = a.Value.RecordId;
        Assert.Null(await find.ExecuteScalarAsync(Ct));

        await using var scopeA = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantA, Ct);
        await using var attach = new NpgsqlCommand("""
            INSERT INTO tenant."FormRecordFiles" ("TenantId", "RecordId", "FieldId", "Position", "FileId")
            VALUES (@tenant, @record, @field, 1, @file)
            """, scopeA);
        attach.Parameters.AddWithValue("tenant", tenantA);
        attach.Parameters.AddWithValue("record", a.Value.RecordId);
        attach.Parameters.AddWithValue("field", fieldA);
        attach.Parameters.AddWithValue("file", foreignFileId);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => attach.ExecuteNonQueryAsync(Ct));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, failure.SqlState);
    }

    [Fact]
    public async Task File_links_migration_reapplies_when_empty_and_refuses_to_drop_existing_links()
    {
        await using var app = ApiFactory.ForMigrationBeforeBankEntities();
        await app.InitializeAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, services.GetRequiredService<ITenantContext>(),
            services.GetServices<IPersistenceModelContributor>());
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToArray();
        var current = Array.FindIndex(applied, id => id.EndsWith("_FormRecordFiles", StringComparison.Ordinal));
        Assert.True(current > 0);
        var previous = applied[current - 1];

        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(applied[current], await db.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.Contains(applied[current], await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.False(db.Database.HasPendingModelChanges());

        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync(app);
        var file = await StageFileAsync(tenantId, fieldId, 0, hostServices: app.Services);
        var captured = await CaptureInScopeAsync(tenantId, capture with { Files = [file] }, app.Services);
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Contains("Form record file links", blocked.MessageText, StringComparison.Ordinal);
        Assert.Contains(applied[current], await db.Database.GetAppliedMigrationsAsync(Ct));
    }

    private async Task<(Guid TenantId, StructuredRecordCapture Capture, Guid FieldId)> CreateFileCaptureAsync(ApiFactory? app = null)
    {
        var host = app ?? factory;
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(host, "Captura de fotos");
        using (client)
        {
            var (formId, versionId, questions) = await CreateAndActivateFormAsync(
                client, tenantId, ownerId, "Parte con fotos", "FOT", FormAudience.Both,
                [new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 2 }],
                host.Services);
            return (tenantId, new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():D}", formId, versionId,
                StructuredRecipient.Member(ownerId), new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc), [], "es-AR"),
                questions[0].GetProperty("fieldId").GetGuid());
        }
    }

    private async Task<StructuredCapturedFile> StageFileAsync(Guid tenantId, Guid fieldId, int position, IServiceProvider? hostServices = null)
    {
        var store = (hostServices ?? factory.Services).GetRequiredService<IFileStore>();
        byte[] bytes = [137, 80, 78, 71, 13, 10, 26, 10];
        using var content = new MemoryStream(bytes);
        var original = await store.PutAsync(new FileObject(Guid.NewGuid(), FileMediaTypes.Png, bytes.Length, FileJournal.Category, tenantId), content, Ct);
        content.Position = 0;
        var thumbnail = await store.PutAsync(new FileObject(Guid.NewGuid(), FileMediaTypes.Jpeg, bytes.Length, FileJournal.Category, tenantId), content, Ct);
        var file = new VerifiedFile(StructuredAnswerRules.RecordFileUse, original.StorageKey, thumbnail.StorageKey, "entrada.png",
            FileMediaTypes.Png, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), 1, 1, tenantId);
        return new StructuredCapturedFile(fieldId, position, file);
    }

    private async Task AssertFileStateAsync(VerifiedFile file, bool exists, bool unconfirmed)
    {
        var store = factory.Services.GetRequiredService<IFileStore>();
        var journal = factory.Services.GetRequiredService<IFileStoreMaintenance>();
        var pending = await journal.ListUnconfirmedFilesAsync(new DateTime(2090, 1, 1, 0, 0, 0, DateTimeKind.Utc), Ct);
        foreach (var key in new[] { file.StorageKey, file.ThumbnailKey! })
        {
            await using var content = await store.OpenReadAsync(key, Ct);
            Assert.Equal(exists, content is not null);
            Assert.Equal(unconfirmed, pending.Any(row => row.StorageKey == key));
        }
    }

    private sealed class InterruptedConfirmationIntake(IFileStore store) : IFileIntake
    {
        public Task<VerifiedFile> StoreDataExportAsync(Func<Utf8JsonWriter, CancellationToken, Task> write, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ConfirmAsync(VerifiedFile file, CancellationToken ct) => throw new IOException("Interrupted confirmation");

        public async Task DiscardAsync(VerifiedFile file, CancellationToken ct)
        {
            await store.DeleteAsync(file.StorageKey, ct);
            if (file.ThumbnailKey is { } thumbnail)
                await store.DeleteAsync(thumbnail, ct);
        }
    }
}
