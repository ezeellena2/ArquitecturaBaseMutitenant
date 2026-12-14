using System.Text;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;

/// <summary>Cuánto volumen siembra la prueba de carga en una organización (E18, KAN-728).</summary>
public sealed record LoadVolume(int Contacts, int Messages, int AuditEntries)
{
    public const int MaxContacts = 200_000;
    public const int MaxMessages = 5_000_000;
    public const int MaxAuditEntries = 2_000_000;

    /// <summary>Topes que cuidan la máquina: una orden con un cero de más no llena el disco del entorno aislado.</summary>
    public void Validate()
    {
        if (Contacts is < 0 or > MaxContacts || Messages is < 0 or > MaxMessages || AuditEntries is < 0 or > MaxAuditEntries)
            throw new ArgumentException("The load volume is out of range.");
        if (Messages > 0 && Contacts == 0) throw new ArgumentException("Messages need at least one contact.");
    }

    public override string ToString() => nameof(LoadVolume);
}

/// <summary>Lo que quedó sembrado: un chat por contacto y los mensajes repartidos en partes iguales.</summary>
public sealed record LoadVolumeCounts(int Contacts, int Chats, long Messages, int AuditEntries)
{
    public override string ToString() => nameof(LoadVolumeCounts);
}

/// <summary>
/// Siembra volumen para la prueba de carga manual (E18, KAN-728, <c>scripts/carga/</c>): contactos, una conversación por
/// contacto en la bandeja de clientes, sus mensajes y entradas de auditoría. Escribe en masa con <c>INSERT … SELECT
/// generate_series</c> por la conexión de superusuario de la base de prueba (la RLS forzada no deja al dueño ver otra
/// organización), y cifra el texto con el mismo protector que usa EF, así la API lo lee como si lo hubiera guardado ella.
/// Solo en Testing.
/// </summary>
public static class LoadVolumeSeeder
{
    public const string SampleText = "Mensaje de la prueba de carga";

    /// <summary>La conexión de superusuario a la base de la prueba, con su nombre propio para no contarla en los pools.</summary>
    public static string SuperuserConnectionString(ApiFactory factory) => new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
    {
        Database = factory.DatabaseName,
        ApplicationName = "mt-carga",
    }.ConnectionString;

    /// <summary>Prende WhatsApp en la organización, con su evento de seguridad, como lo hace Plataforma.</summary>
    public static async Task EnableWhatsAppAsync(IServiceProvider rootServices, Guid tenantId, CancellationToken ct)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        RequireTesting(services);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var feature = TenantFeature.Create(tenantId, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null);
            if (feature.IsFailure) return Task.FromResult(Result.Failure(feature.Error));
            services.GetRequiredService<ITenantFeatureRepository>().Add(feature.Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "Prueba de carga", nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        if (saved.IsFailure) throw new InvalidOperationException("The load organization could not enable WhatsApp.");
    }

    public static async Task<LoadVolumeCounts> SeedAsync(IServiceProvider rootServices, string superuserConnectionString, Guid tenantId,
        Guid channelId, LoadVolume volume, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(volume);
        volume.Validate();
        RequireTesting(rootServices);
        var perChat = volume.Contacts == 0 ? 0 : volume.Messages / volume.Contacts;
        var nowUtc = rootServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        // Mismo propósito y subpropósito que WhatsAppChatContentConverter.Organization: la API lo descifra al leer.
        var cipher = rootServices.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(WhatsAppChatContentConverter.ChatPurpose, tenantId.ToString("N"))
            .Protect(Encoding.UTF8.GetBytes(SampleText));

        await using var connection = new NpgsqlConnection(superuserConnectionString);
        await connection.OpenAsync(ct);
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await ExecuteAsync(connection, transaction, """
                INSERT INTO tenant."WhatsAppCustomers" ("TenantId", "Id", "WaId", "Name", "Tags", "Consent", "CreatedAtUtc", "LastConversationAtUtc")
                SELECT @tenant, gen_random_uuid(), '549' || lpad(g::text, 10, '0'), 'Contacto de carga ' || g, ARRAY['carga'],
                       'NoAnswer', @now - make_interval(mins => g + @perChat), @now - make_interval(mins => g)
                FROM generate_series(1, @contacts) AS g
                """, ct, ("tenant", tenantId), ("now", nowUtc), ("perChat", perChat), ("contacts", volume.Contacts));
            await ExecuteAsync(connection, transaction, """
                INSERT INTO tenant."WhatsAppChats" ("TenantId", "Id", "ChannelId", "CustomerId", "WaId", "Inbox", "AttentionMode", "Pinned",
                    "AwaitingReply", "LastMessageAtUtc", "LastInboundAtUtc", "LastMessagePreview", "StartedAtUtc")
                SELECT c."TenantId", gen_random_uuid(), @channel, c."Id", c."WaId", 'Customers', 'Person', false,
                       true, c."LastConversationAtUtc", c."LastConversationAtUtc", @preview, c."CreatedAtUtc"
                FROM tenant."WhatsAppCustomers" AS c
                WHERE c."TenantId" = @tenant AND 'carga' = ANY (c."Tags")
                """, ct, ("tenant", tenantId), ("channel", channelId), ("preview", cipher));
            await ExecuteAsync(connection, transaction, """
                INSERT INTO tenant."WhatsAppChatMessages" ("TenantId", "Id", "ChatId", "CreatedAtUtc", "Direction", "Kind", "Status", "Text",
                    "SentFromPhone")
                SELECT ch."TenantId", gen_random_uuid(), ch."Id", ch."LastMessageAtUtc" - make_interval(secs => n),
                       CASE WHEN n % 2 = 0 THEN 'Inbound' ELSE 'Outbound' END, 'Text',
                       CASE WHEN n % 2 = 0 THEN 'Received' ELSE 'Read' END, @text, false
                FROM tenant."WhatsAppChats" AS ch
                CROSS JOIN generate_series(0, @perChat - 1) AS n
                WHERE ch."TenantId" = @tenant AND ch."ChannelId" = @channel
                """, ct, ("tenant", tenantId), ("channel", channelId), ("perChat", perChat), ("text", cipher));
            await ExecuteAsync(connection, transaction, """
                INSERT INTO tenant."AuditEntries" ("TenantId", "Id", "Action", "ActorId", "ActorKind", "Changes", "EntityId", "EntityType",
                    "OccurredAtUtc")
                SELECT @tenant, gen_random_uuid(), 'Updated', NULL, 'System', '{}'::jsonb, gen_random_uuid(), 'Company',
                       @now - make_interval(secs => g)
                FROM generate_series(1, @audit) AS g
                """, ct, ("tenant", tenantId), ("now", nowUtc), ("audit", volume.AuditEntries));
            await transaction.CommitAsync(ct);
        }

        // Sin estadísticas nuevas el planificador elegiría como si las tablas siguieran vacías.
        await ExecuteAsync(connection, null, """
            ANALYZE tenant."WhatsAppCustomers", tenant."WhatsAppChats", tenant."WhatsAppChatMessages", tenant."AuditEntries"
            """, ct);
        return new LoadVolumeCounts(volume.Contacts, volume.Contacts, (long)perChat * volume.Contacts, volume.AuditEntries);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 900 };
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void RequireTesting(IServiceProvider services)
    {
        if (!services.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing"))
            throw new InvalidOperationException("Load seeding requires Testing.");
    }
}
