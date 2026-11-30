using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La importación y la entrada bloquean la fila del contacto antes de actualizarlo: si otra transacción lo está cambiando
/// (la entrada del mismo contacto, por este u otro número de la organización), esperan a que termine y guardan sobre lo
/// último, en vez de chocar por versión y revertir la importación entera o reintentar la entrada.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppCustomerRowLockTests(ApiFactory factory)
{
    private const string Import = "/api/organization/whatsapp/contacts/import";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_import_waits_for_a_contact_that_is_being_updated_and_saves_without_a_conflict()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        using (var created = await ImportAsync(client, phone, "Nuevo"))
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        await using var other = await HoldContactAsync(tenantId, phone);
        var importing = ImportAsync(client, phone, "VIP");
        await WaitForContactLockAsync(importing);
        await other.CommitAsync(Ct);

        using var imported = await importing;
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        Assert.Equal(1, (await WhatsAppAttentionJourney.JsonAsync(imported, Ct)).GetProperty("updated").GetInt32());
    }

    [Fact]
    public async Task An_inbound_message_waits_for_its_contact_that_is_being_updated_and_is_processed_on_the_first_attempt()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, numberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        // Un minuto antes: la entrada siguiente cambia la hora de la última conversación del contacto.
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Hola", Ct,
            TimeProvider.System.GetUtcNow().AddMinutes(-1));

        // El webhook deja la entrada en la cola; el procesador la toma mientras otra transacción tiene la fila del contacto.
        using (var received = await WhatsAppAttentionJourney.WebhookAsync(anonymous, Message(numberId, phone, "Sigo acá"), Ct))
            Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await using var other = await HoldContactAsync(tenantId, phone);
        var processing = host.Services.GetServices<IHostedService>().OfType<WhatsAppInboundProcessor>().Single().ProcessPendingAsync(Ct);
        await WaitForContactLockAsync(processing);
        await other.CommitAsync(Ct);

        Assert.Equal(1, await processing);
    }

    /// <summary>
    /// Otra transacción, con una conexión de superusuario a la base de la prueba, cambia el contacto (como una entrada que
    /// registra la conversación) y se queda con su fila hasta el commit.
    /// </summary>
    private async Task<HeldContact> HoldContactAsync(Guid tenantId, string phone)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
        {
            Database = factory.DatabaseName,
        }.ConnectionString);
        await connection.OpenAsync(Ct);
        var held = new HeldContact(connection, await connection.BeginTransactionAsync(Ct));
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE tenant."WhatsAppCustomers" SET "LastConversationAtUtc" = now() WHERE "TenantId" = @tenant AND "WaId" = @phone
            """;
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("phone", phone);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
        return held;
    }

    /// <summary>Espera a que el trabajo quede bloqueado por la fila del contacto (PostgreSQL lo dice), sin dormir a ciegas.</summary>
    private async Task WaitForContactLockAsync(Task work)
    {
        await using var connection = new NpgsqlConnection(factory.BootstrapConnectionString);
        await connection.OpenAsync(Ct);
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (work.IsCompleted) break;
            await using var command = connection.CreateCommand();
            // El servidor es compartido: solo cuenta la espera en la base de esta fábrica.
            command.CommandText = """
                SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock'
                    AND query LIKE '%WhatsAppCustomers%')
                """;
            command.Parameters.AddWithValue("database", factory.DatabaseName);
            if ((bool)(await command.ExecuteScalarAsync(Ct))!) return;
            await Task.Delay(10, Ct);
        }
        Assert.Fail("The work did not wait for the row of the contact that another transaction is updating.");
    }

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, string phone, string tag)
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes($"Teléfono;Etiqueta\n{phone};{tag}"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var content = new MultipartFormDataContent { { file, "file", "contactos.csv" } };
        var request = new HttpRequestMessage(HttpMethod.Post, Import) { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static string Message(string phoneNumberId, string from, string text) => System.Text.Json.JsonSerializer.Serialize(new
    {
        @object = "whatsapp_business_account",
        entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
        {
            messaging_product = "whatsapp",
            metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
            messages = new[] { new
            {
                from = from.TrimStart('+'), id = "wamid.lock." + Guid.NewGuid().ToString("N"), type = "text", text = new { body = text },
                timestamp = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
            } },
        } } } } },
    });

    /// <summary>La transacción que tiene la fila; al descartarla sin commit, la deshace y cierra su conexión.</summary>
    private sealed class HeldContact(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
