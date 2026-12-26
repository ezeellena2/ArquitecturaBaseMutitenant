using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Cuánto limpian en una pasada los trabajos de Formularios.</summary>
public sealed partial class CleanupCapacityTests
{
    /// <summary>Mil organizaciones con cincuenta documentos por día que nadie carga: vencen veinticinco y se borran veinticinco.</summary>
    [Fact(Explicit = true)]
    public Task Form_documents_of_a_day_fit_in_one_run() => MeasureAsync<FormDocumentRetentionJob>(50_000, 5_000,
        """
        SELECT count(*) FROM tenant."FormDocuments" WHERE "State" = 'Proposed' OR "State" = 'Discarded' AND "DiscardReason" = 'Manual'
        """, async world =>
        {
            var receivedAtUtc = World.UtcNow.AddDays(-120);
            var file = StoredFile.Create(new StoredFileData("whatsapp:chat", Guid.NewGuid().ToString("N"), null, "origen.pdf", "application/pdf",
                10, new string('a', 64), null, null), receivedAtUtc);
            var document = FormDocument.Receive(file.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), FormDocumentInbox.Internal, Guid.CreateVersion7(),
                null, receivedAtUtc);
            var link = StoredFileLink.Create(file.Id, FormDocument.FileUse, document.Id);
            await world.SaveAsync(file, document, link);
            await world.CopyAsync("tenant", "StoredFiles", file.Id, 5_000, ("StorageKey", "md5('objeto' || n)"));
            await world.CopyAsync("tenant", "FormDocuments", document.Id, 5_000, ("FileId", World.CopyId("StoredFiles")), ("SourceMessageId", "gen_random_uuid()"),
                ("State", "CASE WHEN n % 2 = 0 THEN 'Proposed' ELSE 'Discarded' END"), ("DiscardReason", "CASE WHEN n % 2 = 0 THEN NULL ELSE 'Manual' END"),
                ("ExpiresAtUtc", "CASE WHEN n % 2 = 0 THEN now() - interval '1 day' END"),
                ("DeleteAtUtc", "CASE WHEN n % 2 = 1 THEN now() - interval '1 day' END"));
            await world.CopyAsync("tenant", "StoredFileLinks", link.Id, 5_000, ("FileId", World.CopyId("StoredFiles")),
                ("ResourceId", World.CopyId("FormDocuments")));
        });

    /// <summary>Un empleado que cargó veinte formularios por día durante cuatro años.</summary>
    [Fact(Explicit = true)]
    public async Task An_account_with_years_of_responses_is_deleted_within_one_notice()
    {
        const int Responses = 20_000;
        await using var world = await World.StartAsync(organizations: 2);
        var (userId, _) = await world.RegisterMemberAsync();
        var submittedAtUtc = World.UtcNow.AddDays(-40);
        var record = FormRecord.CreateMember(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "medicion", "whatsapp", userId, [], submittedAtUtc,
            submittedAtUtc);
        await world.SaveAsync(record);
        await world.CopyAsync("tenant", "FormRecords", record.Id, Responses, ("TenantId", "(@organizations)[1]"), ("Number", "n + 1"),
            ("SourceKey", "'medicion-' || n"));

        await MeasureDeletionAsync(world, userId, $"{Responses:N0} responses in one organization");
    }
}
