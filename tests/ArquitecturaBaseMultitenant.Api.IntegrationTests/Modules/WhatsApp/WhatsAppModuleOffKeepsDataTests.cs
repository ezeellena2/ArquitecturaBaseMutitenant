using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Apagar no borra datos (ADR 0069) ni acumula remitentes nuevos (KAN-57): Plataforma apaga WhatsApp de una organización con su
/// <c>PUT</c>, sus rutas dan 404 y sus chats, mensajes y contactos siguen en la base; los mensajes entrantes que llegan luego
/// reciben 200 sin guardar contacto ni mensaje, la purga de siempre vacía solo lo que venció, y al prenderlo otra vez se ve igual.
/// Un Flow que ya no se usa no se depreca en Meta mientras está apagado, y sí al prenderlo (E17, B11).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppModuleOffKeepsDataTests(ApiFactory factory)
{
    private const string Conversations = "/api/organization/whatsapp/customers/conversations";
    private const string Contacts = "/api/organization/whatsapp/contacts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Turning_it_off_hides_its_routes_keeps_its_rows_lets_the_usual_purge_run_and_turning_it_on_shows_them_the_same()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var platform = WhatsAppAttentionJourney.Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct, enable: false);

        // Plataforma lo prende y la organización lo usa: su número y dos clientes que le escriben (dos chats y dos contactos).
        var version = await TurnAsync(platform, tenant, true, 0);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(client, phoneNumberId, Ct))
            Assert.True(connected.IsSuccessStatusCode, $"{(int)connected.StatusCode}: {await connected.Content.ReadAsStringAsync(Ct)}");
        var kept = await ChatAsync(host, client, phoneNumberId, "kept");
        var expired = await ChatAsync(host, client, phoneNumberId, "expired");
        await AgeAsync(tenant, expired.Id, 4000);
        var before = await ViewAsync(client, kept.Id);
        Assert.NotNull(Item(before.Conversations, expired.Id));
        var rows = await CountAsync(host, tenant);
        Assert.Equal((2, 2), (rows.Chats, rows.Customers));

        // Apagado: sus rutas dan 404 y sus filas siguen en la base.
        version = await TurnAsync(platform, tenant, false, version);
        foreach (var path in new[] { Conversations, $"{Conversations}/{kept.Id:D}", Contacts })
        {
            using var hidden = await client.GetAsync(path, Ct);
            Assert.True(hidden.StatusCode == HttpStatusCode.NotFound, $"{path}: {(int)hidden.StatusCode}");
        }
        Assert.Equal(rows, await CountAsync(host, tenant));

        // E17 (B11): el Flow de una versión que ya no se usa queda pendiente, porque con el módulo apagado el worker no llama a Meta.
        var forms = new WhatsAppFlowDeprecationTests.FakeFormSource();
        var meta = new WhatsAppFlowDeprecationTests.FakeFlowClient();
        await using var deprecationHost = host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => WhatsAppFlowDeprecationTests.UseFakes(services, forms, meta)));
        var binding = await SeedFlowBindingAsync(host, tenant, phoneNumberId);
        forms.Retired.Add(binding.VersionId);
        await RunDeprecationAsync(deprecationHost);
        Assert.DoesNotContain(meta.Deprecations, call => call.MetaFlowId == binding.MetaFlowId);
        Assert.Null((await ReadBindingAsync(host, tenant, binding.Id)).DeprecationState);

        // Con el módulo apagado (KAN-57), el webhook responde 200 pero descarta la entrada de un remitente nuevo sin crear
        // WhatsAppContact ni WhatsAppMessage ni tocar la organización.
        var sender = WhatsAppAttentionJourney.NewPhone();
        var wamid = await ReceiveAsync(host, phoneNumberId, sender, "Hola con el módulo apagado");
        Assert.Equal(rows, await CountAsync(host, tenant));
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppContact>().AsNoTracking()
                .AnyAsync(value => value.WaId == sender, Ct));
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
                .AnyAsync(value => value.Wamid == wamid, Ct));

        // La purga de siempre sigue con el módulo apagado: vacía el chat vencido y no toca el otro ni borra filas.
        var runner = host.Services.GetRequiredService<TenantJobRunner>();
        using var worker = new WhatsAppMessageRetentionWorker(host.Services.GetRequiredService<IServiceScopeFactory>(), runner, host.Services.GetRequiredService<IExclusiveSlots>(),
            host.Services.GetRequiredService<TimeProvider>(), NullLogger<WhatsAppMessageRetentionWorker>.Instance);
        var cleared = 0;
        await runner.RunAsync([tenant], async (services, ct) => cleared += await worker.PurgeOrganizationAsync(services, ct), Ct);
        Assert.True(cleared > 0);
        Assert.Equal(new string?[] { null }, await TextsAsync(host, tenant, expired.Id));
        Assert.Equal(new string?[] { kept.Mark }, await TextsAsync(host, tenant, kept.Id));
        Assert.Equal(rows, await CountAsync(host, tenant));

        // Prendido otra vez, se ve igual, y el worker depreca el Flow que quedó pendiente.
        await TurnAsync(platform, tenant, true, version);
        await RunDeprecationAsync(deprecationHost);
        Assert.Single(meta.Deprecations, call => call.MetaFlowId == binding.MetaFlowId);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await ReadBindingAsync(host, tenant, binding.Id)).DeprecationState);
        var after = await ViewAsync(client, kept.Id);
        Assert.Equal(before.Detail, after.Detail);
        Assert.Equal(Item(before.Conversations, kept.Id), Item(after.Conversations, kept.Id));
        Assert.NotNull(Item(after.Conversations, expired.Id));
        var contacts = before.Contacts.GetProperty("contacts").GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal(2, contacts.Length);
        Assert.All(contacts, id => Assert.Equal(Item(before.Contacts, id), Item(after.Contacts, id)));
    }

    /// <summary>Un Flow publicado en Meta en la WABA del número de la organización.</summary>
    private static async Task<WhatsAppFlowBinding> SeedFlowBindingAsync(WebApplicationFactory<Program> host, Guid tenant, string phoneNumberId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        WhatsAppFlowBinding? binding = null;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var wabaId = await db.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.PhoneNumberId == phoneNumberId)
                .Select(value => value.WabaId).SingleAsync(ct);
            binding = WhatsAppFlowDeprecationTests.PublishedBinding(wabaId, "390001",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            db.Add(binding);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return binding!;
    }

    private static async Task RunDeprecationAsync(WebApplicationFactory<Program> host)
    {
        using var worker = WhatsAppFlowDeprecationTests.Worker(host.Services, host.Services.GetRequiredService<TimeProvider>());
        await worker.RunOnceAsync(Ct);
    }

    private static async Task<WhatsAppFlowBinding> ReadBindingAsync(WebApplicationFactory<Program> host, Guid tenant, Guid bindingId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().AsNoTracking()
            .SingleAsync(value => value.Id == bindingId, Ct);
    }

    /// <summary>Plataforma prende o apaga el módulo con la pestaña «Módulos», con la versión que leyó.</summary>
    private static async Task<uint> TurnAsync(HttpClient platform, Guid tenant, bool enabled, uint version)
    {
        using var saved = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenant:D}/features/{WhatsAppFeature.Key}",
            new { enabled, source = "Manual", version, reason = enabled ? "Prender WhatsApp" : "Apagar WhatsApp" }, Ct);
        return await SavedVersion.ReadAsync(saved, Ct);
    }

    private sealed record View(JsonElement Conversations, string Detail, JsonElement Contacts);

    private static async Task<View> ViewAsync(HttpClient client, Guid chatId)
    {
        var detail = await ReadAsync(client, $"{Conversations}/{chatId:D}");
        return new(JsonDocument.Parse(await ReadAsync(client, Conversations)).RootElement.Clone(), detail,
            JsonDocument.Parse(await ReadAsync(client, Contacts)).RootElement.Clone());
    }

    private static async Task<string> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        return body;
    }

    /// <summary>El elemento de una lista con ese id, en texto, o null si no está.</summary>
    private static string? Item(JsonElement root, Guid id) => root.ValueKind switch
    {
        JsonValueKind.Object when root.TryGetProperty("id", out var value) && value.ValueKind == JsonValueKind.String
            && value.GetGuid() == id => root.GetRawText(),
        JsonValueKind.Object => root.EnumerateObject().Select(property => Item(property.Value, id)).FirstOrDefault(found => found is not null),
        JsonValueKind.Array => root.EnumerateArray().Select(element => Item(element, id)).FirstOrDefault(found => found is not null),
        _ => null,
    };

    /// <summary>Un cliente nuevo le escribe al número de la organización: un chat con un solo mensaje entrante.</summary>
    private static async Task<(Guid Id, string Mark)> ChatAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId,
        string label)
    {
        var customer = WhatsAppAttentionJourney.NewPhone();
        var mark = $"{label}-{Guid.NewGuid():N}";
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, customer, mark, Ct);
        var list = JsonDocument.Parse(await ReadAsync(client, Conversations)).RootElement;
        var id = list.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("displayNumber").GetString() == customer).GetProperty("id").GetGuid();
        return (id, mark);
    }

    /// <summary>La entrada de un cliente por el webhook, con el procesador que la atiende; devuelve su identificador de Meta.</summary>
    private static async Task<string> ReceiveAsync(WebApplicationFactory<Program> host, string phoneNumberId, string from, string text)
    {
        var wamid = "wamid.off." + Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                messages = new[] { new
                {
                    from = from.TrimStart('+'), id = wamid, type = "text", text = new { body = text },
                    timestamp = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                } },
            } } } } },
        });
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using (var received = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct))
            Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
            .OfType<ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound.WhatsAppInboundProcessor>().Single().ProcessPendingAsync(Ct);
        return wamid;
    }

    /// <summary>El chat y sus mensajes pasan a tener la edad pedida (mt_owner respeta la RLS: con la organización en el alcance).</summary>
    private async Task AgeAsync(Guid tenantId, Guid chatId, int days)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }
        foreach (var sql in new[]
        {
            """UPDATE tenant."WhatsAppChatMessages" SET "CreatedAtUtc" = "CreatedAtUtc" - @days * interval '1 day' WHERE "ChatId" = @chat""",
            """UPDATE tenant."WhatsAppChats" SET "LastMessageAtUtc" = "LastMessageAtUtc" - @days * interval '1 day' WHERE "Id" = @chat""",
        })
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("days", days);
            command.Parameters.AddWithValue("chat", chatId);
            Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0);
        }
        await transaction.CommitAsync(Ct);
    }

    /// <summary>Las filas de la organización: sus chats, sus mensajes y sus contactos (<see cref="WhatsAppCustomer"/>, los de la
    /// pestaña «Contactos»). <see cref="WhatsAppContact"/> no entra: es el contacto técnico global, compartido con las demás
    /// organizaciones y con los otros tests que corren a la vez.</summary>
    private sealed record Rows(int Chats, int Messages, int Customers);

    private static async Task<Rows> CountAsync(WebApplicationFactory<Program> host, Guid tenant)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return new(await db.Set<WhatsAppChat>().CountAsync(Ct), await db.Set<WhatsAppChatMessage>().CountAsync(Ct),
            await db.Set<WhatsAppCustomer>().CountAsync(Ct));
    }

    private static async Task<string?[]> TextsAsync(WebApplicationFactory<Program> host, Guid tenant, Guid chatId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.ChatId == chatId && message.Direction == WhatsAppMessageDirection.Inbound)
            .Select(message => message.Text).ToArrayAsync(Ct);
    }
}
