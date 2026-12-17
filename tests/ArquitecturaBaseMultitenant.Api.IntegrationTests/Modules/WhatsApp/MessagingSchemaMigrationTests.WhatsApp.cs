using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed partial class MessagingSchemaMigrationTests
{
    [Fact]
    public async Task WhatsApp_assistant_queue_rollback_keeps_immediate_and_scheduled_envelopes()
    {
        const string current = "20261212143951_WhatsAppAssistantQueue";
        const string previous = "20261212143950_ConversationTopicAudit";
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(current, ct);
        var envelopeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging.wolverine_queue_whatsappassistant (id, body, message_type)
            VALUES ({envelopeId}, {new byte[] { 1 }}, 'whatsapp.transcribe-chat-audio')
            """, ct);
        await AssertDownRefusedAsync();
        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_whatsappassistant WHERE id = {envelopeId}", ct));

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO messaging.wolverine_queue_whatsappassistant_scheduled (id, body, message_type, execution_time)
            VALUES ({envelopeId}, {new byte[] { 1 }}, 'whatsapp.run-assistant-turn', now() + interval '1 hour')
            """, ct);
        await AssertDownRefusedAsync();
        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_whatsappassistant_scheduled WHERE id = {envelopeId}", ct));

        await migrator.MigrateAsync(previous, ct);
        await AssertQueuesAsync(present: false);
        await migrator.MigrateAsync(current, ct);
        await AssertQueuesAsync(present: true);

        async Task AssertDownRefusedAsync()
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
            await AssertQueuesAsync(present: true);
        }

        async Task AssertQueuesAsync(bool present)
        {
            var existing = await QueuesExistAsync();
            Assert.Equal([present, present, true], existing);
        }

        Task<bool[]> QueuesExistAsync() => db.Database.SqlQuery<bool[]>($"""
            SELECT ARRAY[
                to_regclass('messaging.wolverine_queue_whatsappassistant') IS NOT NULL,
                to_regclass('messaging.wolverine_queue_whatsappassistant_scheduled') IS NOT NULL,
                to_regclass('messaging.wolverine_queue_whatsapp') IS NOT NULL] AS "Value"
            """).SingleAsync(ct);
    }
}
