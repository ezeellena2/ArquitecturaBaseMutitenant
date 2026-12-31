using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B6 de la E11, plantillas de la organización: van a Meta en la cuenta de cada número con su nombre de Meta, la cultura
/// como la pide Meta y los ejemplos; una Marketing lleva «No recibir más». El estado y la categoría siguen a los webhooks.
/// Otra organización no la ve; borrarla la quita de Meta; sin número, Meta no puede recibirla.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTemplateManagementTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Document_headers_round_trip_and_synchronization_keeps_them_out_of_plain_message_options()
    {
        const string path = "/api/organization/whatsapp/templates";
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        using var created = await WhatsAppAttentionJourney.PostAsync(owner, path, new
        {
            name = "Comprobante",
            category = "Utility",
            language = "es-AR",
            body = "Te enviamos el comprobante.",
            headerFormat = "Document",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var document = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
        var documentId = document.GetProperty("id").GetGuid();
        Assert.Equal("Document", document.GetProperty("headerFormat").GetString());
        Assert.Equal(WhatsAppTemplateHeaderFormat.Document, Assert.Single(templates.Created).Submission.HeaderFormat);

        using var plainCreated = await WhatsAppAttentionJourney.PostAsync(owner, path, new
        {
            name = "Recordatorio",
            category = "Utility",
            language = "es-AR",
            body = "Te recordamos el turno.",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, plainCreated.StatusCode);
        var plain = await WhatsAppAttentionJourney.JsonAsync(plainCreated, Ct);
        var plainId = plain.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("headerFormat").ValueKind);

        var wabaId = "waba-" + phoneNumberId;
        var plainApproved = new WhatsAppMetaTemplate("2", "recordatorio", "es_AR", WhatsAppTemplateStatus.Approved,
            WhatsAppTemplateCategory.Utility, null)
        { HeaderRead = true };
        templates.Accounts[wabaId] =
        [
            new("1", "comprobante", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)
            {
                HeaderRead = true,
                HeaderFormat = WhatsAppTemplateHeaderFormat.Document,
            },
            plainApproved,
        ];
        await WhatsAppTemplateSyncTests.SyncOrganizationAsync(host, tenantId);

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var reader = scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateReader>();
        var page = new WhatsAppTemplateOptionListRequest();
        var plainOptions = await reader.ListApprovedAsync(false, wabaId, [WhatsAppTemplateCategory.Utility], false, page, Ct);
        Assert.Equal(plainId, Assert.Single(plainOptions.Items).Id);
        var ruleOptions = await reader.ListApprovedAsync(false, wabaId, [WhatsAppTemplateCategory.Utility], false, page, Ct,
            includeDocumentHeaders: true);
        Assert.Equal(WhatsAppTemplateHeaderFormat.Document, Assert.Single(ruleOptions.Items, item => item.Id == documentId).HeaderFormat);

        templates.Accounts[wabaId] = [plainApproved with { HeaderFormat = WhatsAppTemplateHeaderFormat.Document }, templates.Accounts[wabaId][0]];
        await WhatsAppTemplateSyncTests.SyncOrganizationAsync(host, tenantId);
        Assert.Equal(WhatsAppTemplateHeaderFormat.Document, (await reader.FindAsync(false, plainId, Ct))?.HeaderFormat);
    }

    [Fact]
    public async Task A_template_goes_to_Meta_follows_its_webhooks_and_is_deleted_there_too()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        using (var withoutNumber = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", Template("Sin número"), Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, withoutNumber.StatusCode);
            Assert.Equal(WhatsAppErrors.TemplateNumberRequiredCode, (await WhatsAppAttentionJourney.JsonAsync(withoutNumber, Ct)).GetProperty("code").GetString());
        }
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var wabaId = "waba-" + phoneNumberId;

        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", Template("Promo de Otoño"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var template = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
        var id = template.GetProperty("id").GetGuid();
        Assert.Equal("Promo de Otoño", template.GetProperty("name").GetString());
        Assert.Equal("Pending", template.GetProperty("status").GetString());
        Assert.Equal([("es-AR", "Marketing")], Languages(template));
        Assert.Equal([("nombre", "Ana"), ("oferta", "20%")], template.GetProperty("variables").EnumerateArray()
            .Select(value => (value.GetProperty("label").GetString(), value.GetProperty("example").GetString())));
        var (account, submission) = Assert.Single(templates.Created);
        Assert.Equal(wabaId, account);
        Assert.Equal(("promo_de_otono", "es_AR", WhatsAppTemplateCategory.Marketing), (submission.MetaName, submission.MetaLanguage, submission.Category));
        Assert.Equal(["Ana", "20%"], submission.Examples);
        Assert.Equal("No recibir más", submission.UnsubscribeButton);

        using (var taken = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", Template("promo de otoño"), Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
            Assert.Equal(WhatsAppErrors.TemplateNameTakenCode, (await WhatsAppAttentionJourney.JsonAsync(taken, Ct)).GetProperty("code").GetString());
        }
        using (var gaps = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Con saltos", category = "Utility", language = "es-AR", body = "Hola {{2}}", variables = new[] { new { label = "dato", example = "x" } } }, Ct))
            Assert.Equal(HttpStatusCode.BadRequest, gaps.StatusCode);

        // Meta la aprueba y después la pasa a Utility: la plantilla sigue a sus webhooks.
        await TemplateWebhookAsync(owner, wabaId, "message_template_status_update", new
        {
            @event = "APPROVED",
            message_template_id = 1L,
            message_template_name = "promo_de_otono",
            message_template_language = "es_AR",
            reason = "NONE",
            message_template_category = "MARKETING"
        });
        await TemplateWebhookAsync(owner, wabaId, "template_category_update", new
        {
            message_template_id = 1L,
            message_template_name = "promo_de_otono",
            message_template_language = "es-AR",
            previous_category = "MARKETING",
            new_category = "UTILITY"
        });
        var approved = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{id}", Ct));
        Assert.Equal(("Approved", "Utility"), (approved.GetProperty("status").GetString(), approved.GetProperty("category").GetString()));
        Assert.Equal([("es-AR", "Utility")], Languages(approved));
        var list = await JsonAsync(await owner.GetAsync("/api/organization/whatsapp/templates?status=Approved", Ct));
        Assert.Equal(1, list.GetProperty("approved").GetInt32());
        Assert.Equal(id, Assert.Single(list.GetProperty("templates").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        await AssertCatalogCulturesAsync(owner, list);

        await TemplateWebhookAsync(owner, wabaId, "message_template_status_update", new
        {
            @event = "REJECTED",
            message_template_id = 1L,
            message_template_name = "promo_de_otono",
            message_template_language = "es_AR",
            reason = "INVALID_FORMAT"
        });
        var rejected = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{id}", Ct));
        Assert.Equal("Rejected", rejected.GetProperty("status").GetString());
        Assert.Contains("formato", rejected.GetProperty("rejectionReason").GetString(), StringComparison.Ordinal);

        // Otra organización no la ve.
        using var other = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, other, Ct);
        using (var foreign = await other.GetAsync($"/api/organization/whatsapp/templates/{id}", Ct)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(0, (await JsonAsync(await other.GetAsync("/api/organization/whatsapp/templates", Ct))).GetProperty("templates").GetProperty("totalCount").GetInt32());
        using (var foreignDelete = await other.DeleteAsync($"/api/organization/whatsapp/templates/{id}?version={rejected.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);

        using (var deleted = await owner.DeleteAsync($"/api/organization/whatsapp/templates/{id}?version={rejected.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal((wabaId, "promo_de_otono"), Assert.Single(templates.Deleted));
        using (var gone = await owner.GetAsync($"/api/organization/whatsapp/templates/{id}", Ct)) Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Recategorized_utility_template_goes_without_unsubscribe_button_in_a_chat_and_never_in_a_broadcast()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct)) Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var wabaId = "waba-" + phoneNumberId;

        using var createdUtility = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Aviso recategorizado",
            category = "Utility",
            language = "es-AR",
            body = "Tu turno es el {{1}}.",
            variables = new[] { new { label = "fecha", example = "lunes" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdUtility.StatusCode);
        var utilityId = (await WhatsAppAttentionJourney.JsonAsync(createdUtility, Ct)).GetProperty("id").GetGuid();

        using var createdMarketing = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Promo con baja",
            category = "Marketing",
            language = "es-AR",
            body = "Esta semana tenés {{1}} de descuento.",
            variables = new[] { new { label = "oferta", example = "20%" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdMarketing.StatusCode);
        var marketingId = (await WhatsAppAttentionJourney.JsonAsync(createdMarketing, Ct)).GetProperty("id").GetGuid();

        // Meta aprueba las dos y pasa la Utility a Marketing: la plantilla en Meta sigue sin botón «No recibir más».
        templates.Accounts[wabaId] =
        [
            new("1", "aviso_recategorizado", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null),
            new("2", "promo_con_baja", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null),
        ];
        await host.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunOnceAsync(Ct);

        var recategorized = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{utilityId}", Ct));
        Assert.Equal(("Approved", "Marketing"), (recategorized.GetProperty("status").GetString(), recategorized.GetProperty("category").GetString()));

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var ana = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, ana, "Hola", Ct);
        var contact = Assert.Single((await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts?search={Uri.EscapeDataString(ana)}", Ct)))
            .GetProperty("contacts").GetProperty("items").EnumerateArray());
        using (var consent = await owner.PutAsJsonAsync($"/api/organization/whatsapp/contacts/{contact.GetProperty("id").GetGuid()}",
            new { name = "Ana", tags = Array.Empty<string>(), consent = "Accepted", version = contact.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, consent.StatusCode);

        var chatId = Assert.Single((await JsonAsync(await owner.GetAsync(
            $"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(ana)}", Ct))).GetProperty("conversations")
            .GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        using (var sentUtility = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{chatId}/templates",
            new { templateId = utilityId, variables = new[] { "lunes" } }, Ct))
            Assert.Equal(HttpStatusCode.Created, sentUtility.StatusCode);
        using (var sentMarketing = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{chatId}/templates",
            new { templateId = marketingId, variables = new[] { "20%" } }, Ct))
            Assert.Equal(HttpStatusCode.Created, sentMarketing.StatusCode);

        // En una difusión no (KAN-45, whatsapp.md): no se ofrece y el alta y la estimación la rechazan; la Marketing creada con el
        // botón sí se ofrece.
        var options = (await JsonAsync(await owner.GetAsync("/api/organization/whatsapp/broadcasts/template-options", Ct))).GetProperty("items")
            .EnumerateArray().Select(option => option.GetProperty("templateId").GetGuid()).ToArray();
        Assert.Equal([marketingId], options);
        await WithoutUnsubscribeAsync(await owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={utilityId}&kind=AllAccepting", Ct));
        await WithoutUnsubscribeAsync(await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/broadcasts", new
        {
            name = "Difusión recategorizada",
            templateId = utilityId,
            variables = new[] { "martes" },
            audience = new { kind = "AllAccepting" },
            scheduledAtUtc = (DateTime?)null,
        }, Ct));

        // Una que ya estaba programada con ella (la creó la versión anterior mientras convivían) tampoco sale: queda «No llegó» con el motivo.
        var stale = await AddBroadcastAsync(host, tenantId, utilityId, contact.GetProperty("id").GetGuid(), ana);
        await SignalQueue.ConsumeAsync(host, new CheckWhatsAppBroadcasts(tenantId), Ct);
        var recipient = Assert.Single((await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/broadcasts/{stale}", Ct)))
            .GetProperty("recipients").GetProperty("items").EnumerateArray());
        Assert.Equal(("Failed", "Esa plantilla no sirve para difusiones: Meta la pasó a Marketing y no tiene el botón «No recibir más». Creá una plantilla de Marketing."),
            (recipient.GetProperty("status").GetString(), recipient.GetProperty("failureReason").GetString()));

        var queued = (await OutboxAsync(host)).Where(message => message.To == ana).ToArray();
        var utilityInChat = Assert.Single(queued, message => message.TemplateName == "aviso_recategorizado");
        Assert.True(utilityInChat.BodyParameters.SequenceEqual(["lunes"]));
        Assert.Null(utilityInChat.QuickReplyPayload);
        var marketingInChat = Assert.Single(queued, message => message.TemplateName == "promo_con_baja");
        Assert.Equal(BotButtons.Unsubscribe, marketingInChat.QuickReplyPayload);
    }

    private static async Task WithoutUnsubscribeAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var problem = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
            Assert.Equal(WhatsAppErrors.BroadcastTemplateWithoutUnsubscribeCode, problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("templateId", out _));
        }
    }

    /// <summary>Una difusión ya guardada con esa plantilla, para el contacto, como la dejaba la versión anterior.</summary>
    private static async Task<Guid> AddBroadcastAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid templateId, Guid customerId, string waId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var broadcast = WhatsAppBroadcast.Create("Difusión vieja", templateId, "Aviso recategorizado", ["martes"], WhatsAppAudienceKind.AllAccepting,
            null, null, 1, new Money(0.06m, CurrencyCode.Create("USD").Value));
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Set<WhatsAppBroadcast>().Add(broadcast);
            context.Set<WhatsAppBroadcastRecipient>().Add(WhatsAppBroadcastRecipient.Create(broadcast.Id, customerId, PhoneNumber.Create(waId).Value, nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return broadcast.Id;
    }

    private static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp" && value.EncryptedPayload != string.Empty)
            .OrderBy(value => value.CreatedAtUtc).ThenBy(value => value.Id).ToArrayAsync(Ct);
        var messages = new List<WhatsAppOutboundMessage>();
        foreach (var row in rows)
        {
            try { messages.Add(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload))!); }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return messages;
    }

    [Fact]
    public async Task The_rate_table_has_the_official_rates_in_force_since_october_2026()
    {
        // En Testing el seed no corre al arrancar: se pide, como al iniciar la API.
        await factory.Services.SeedDatabaseAsync(Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var rates = scope.ServiceProvider.GetRequiredService<IWhatsAppRateReader>();
        var marketing = await rates.FindAsync("AR", WhatsAppPricingCategory.Marketing, new DateOnly(2026, 10, 14), Ct);
        Assert.Equal((0.0618m, "USD"), (marketing!.Amount, marketing.Currency.Value));
        Assert.Equal(0.026m, (await rates.FindAsync("AR", WhatsAppPricingCategory.Service, new DateOnly(2026, 10, 14), Ct))!.Amount);
        Assert.Null(await rates.FindAsync("AR", WhatsAppPricingCategory.Marketing, new DateOnly(2026, 9, 30), Ct));
    }

    private static object Template(string name) => new
    {
        name,
        category = "Marketing",
        language = "es-AR",
        body = "Hola {{1}}, esta semana tenés {{2}} de descuento.",
        variables = new[] { new { label = "nombre", example = "Ana" }, new { label = "oferta", example = "20%" } },
    };

    /// <summary>CC24: toda cultura de una plantilla, del sistema o propia, es una del catálogo que lee el front.</summary>
    internal static async Task AssertCatalogCulturesAsync(HttpClient client, JsonElement list)
    {
        var catalog = (await JsonAsync(await client.GetAsync("/api/reference-data/cultures", Ct))).EnumerateArray()
            .Select(culture => culture.GetProperty("code").GetString()).ToHashSet(StringComparer.Ordinal);
        var used = list.GetProperty("templates").GetProperty("items").EnumerateArray()
            .SelectMany(template => template.GetProperty("languages").EnumerateArray())
            .Select(language => language.GetProperty("culture").GetString()).ToArray();
        Assert.NotEmpty(used);
        Assert.All(used, culture => Assert.Contains(culture, catalog));
    }

    internal static string?[] SystemNames(JsonElement page) =>
        [.. page.GetProperty("templates").GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString())];

    internal static IEnumerable<(string?, string?)> Languages(JsonElement template) => template.GetProperty("languages").EnumerateArray()
        .Select(value => (value.GetProperty("culture").GetString(), value.GetProperty("category").GetString()));

    internal static async Task TemplateWebhookAsync(HttpClient client, string wabaId, string field, object value)
    {
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = wabaId, time = 1_760_000_000L,
            changes = new[] { new { field, value } } } }
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(client, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using (response) return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }
}

/// <summary>
/// B6 de la E11, plantillas de Plataforma: «Para consultas» son solo Utility; las 17 del sistema se leen con sus dos idiomas
/// (la invitación es Marketing en español y Utility en inglés) y con el estado que trae la sincronización con Meta. Base
/// propia: el número de Plataforma es global.
/// </summary>
public sealed class PlatformWhatsAppTemplateManagementTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consultation_templates_are_utility_and_system_templates_show_both_languages_and_their_state_in_Meta()
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-platform-" + phoneNumberId;
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            ["WhatsApp:AccessToken"] = "configured-token",
            ["WhatsApp:BusinessAccountId"] = wabaId,
        }, templates: templates);
        using var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        using (var number = await client.GetAsync("/api/platform/whatsapp/number", Ct)) Assert.Equal(HttpStatusCode.OK, number.StatusCode);

        using (var reserved = await WhatsAppAttentionJourney.PostAsync(client, "/api/platform/whatsapp/templates",
            new { name = "Código ingreso", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct))
            Assert.Equal(HttpStatusCode.Conflict, reserved.StatusCode);
        Assert.Empty(templates.Created);
        using (var marketing = await WhatsAppAttentionJourney.PostAsync(client, "/api/platform/whatsapp/templates",
            new { name = "Promo", category = "Marketing", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct))
            Assert.Equal(HttpStatusCode.BadRequest, marketing.StatusCode);
        using var created = await WhatsAppAttentionJourney.PostAsync(client, "/api/platform/whatsapp/templates",
            new
            {
                name = "Seguimiento",
                category = "Utility",
                language = "es-AR",
                body = "Hola {{1}}, seguimos tu consulta.",
                variables = new[] { new { label = "nombre", example = "Ana" } }
            }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal((wabaId, "seguimiento"), Assert.Single(templates.Created) is var (waba, submission) ? (waba, submission.MetaName) : default);
        Assert.Null(templates.Created.Single().Submission.UnsubscribeButton);

        var consultations = await JsonAsync(await client.GetAsync("/api/platform/whatsapp/templates", Ct));
        Assert.Equal((1, 17), (consultations.GetProperty("consultations").GetInt32(), consultations.GetProperty("system").GetInt32()));
        Assert.Equal("Seguimiento", Assert.Single(consultations.GetProperty("templates").GetProperty("items").EnumerateArray()).GetProperty("name").GetString());

        // Meta tiene el código aprobado en sus dos idiomas y la invitación en español: la sincronización lo trae.
        templates.Accounts[wabaId] =
        [
            new("1", "codigo_ingreso", "es", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Authentication, null),
            new("2", "codigo_ingreso", "en", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Authentication, null),
            new("3", "invitacion_organizacion", "es", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null),
            new("1", "seguimiento", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null),
        ];
        await host.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunOnceAsync(Ct);

        var system = await JsonAsync(await client.GetAsync("/api/platform/whatsapp/templates?group=System&pageSize=50", Ct));
        var items = system.GetProperty("templates").GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(17, items.Length);
        var notice = items.Single(item => item.GetProperty("name").GetString() == "soporte_novedad");
        Assert.Equal([("es-AR", "Utility"), ("en-US", "Utility")], WhatsAppTemplateManagementTests.Languages(notice));
        Assert.All(items, item => Assert.True(item.GetProperty("isSystem").GetBoolean()));
        var code = items.Single(item => item.GetProperty("name").GetString() == "codigo_ingreso");
        Assert.Equal("Approved", code.GetProperty("status").GetString());
        Assert.Equal("Código de ingreso", code.GetProperty("title").GetString());
        var invitation = items.Single(item => item.GetProperty("name").GetString() == "invitacion_organizacion");
        // A Meta le van es y en; la respuesta trae la cultura del catálogo de cada idioma (CC24).
        Assert.Equal([("es-AR", "Marketing"), ("en-US", "Utility")], WhatsAppTemplateManagementTests.Languages(invitation));
        await WhatsAppTemplateManagementTests.AssertCatalogCulturesAsync(client, system);
        await WhatsAppTemplateManagementTests.AssertCatalogCulturesAsync(client, consultations);
        Assert.Equal(("Pending", "Marketing"), (invitation.GetProperty("status").GetString(), invitation.GetProperty("category").GetString()));
        Assert.Equal(3, invitation.GetProperty("variables").GetArrayLength());
        Assert.Equal(1, system.GetProperty("approved").GetInt32());
        // Las del sistema ordenan por la columna pedida (264): el estado por su circuito y, con el mismo estado, el título.
        var byTitle = WhatsAppTemplateManagementTests.SystemNames(system);
        async Task<string?[]> SortedSystemAsync(string sort) => WhatsAppTemplateManagementTests.SystemNames(await JsonAsync(await client.GetAsync(
            $"/api/platform/whatsapp/templates?group=System&pageSize=50&sort={sort}", Ct)));
        string?[] pending = [.. byTitle.Where(name => name != "codigo_ingreso")];
        var (byStatus, byStatusDescending, byTitleDescending) =
            (await SortedSystemAsync("status"), await SortedSystemAsync("-status"), await SortedSystemAsync("-name"));
        Assert.Equal([.. pending, "codigo_ingreso"], byStatus);
        Assert.Equal(["codigo_ingreso", .. pending], byStatusDescending);
        Assert.Equal(byTitle.Reverse(), byTitleDescending);
        foreach (var sort in WhatsAppTemplateListRequest.SortableFields.SelectMany(field => new[] { field, "-" + field }))
            Assert.Equal(17, (await SortedSystemAsync(sort)).Length);
        using (var systemDetail = await client.GetAsync($"/api/platform/whatsapp/templates/{code.GetProperty("id").GetGuid()}", Ct))
            Assert.Equal(HttpStatusCode.OK, systemDetail.StatusCode);
        using (var systemDelete = await client.DeleteAsync($"/api/platform/whatsapp/templates/{code.GetProperty("id").GetGuid()}?version=0", Ct))
            Assert.Equal(HttpStatusCode.NotFound, systemDelete.StatusCode);
        var followUp = Assert.Single((await JsonAsync(await client.GetAsync("/api/platform/whatsapp/templates?group=Consultations", Ct)))
            .GetProperty("templates").GetProperty("items").EnumerateArray());
        Assert.Equal("Approved", followUp.GetProperty("status").GetString());

        // En una consulta sale la plantilla «Para consultas» aprobada, con sus valores.
        var platformNumber = (await JsonAsync(await client.GetAsync("/api/platform/whatsapp/number", Ct))).GetProperty("number");
        using (var on = await client.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = platformNumber.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var person = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, person, "Hola, tengo una consulta", Ct);
        var chat = Assert.Single((await JsonAsync(await client.GetAsync($"/api/platform/whatsapp/conversations?search={Uri.EscapeDataString(person)}", Ct)))
            .GetProperty("conversations").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var option = Assert.Single((await JsonAsync(await client.GetAsync($"/api/platform/whatsapp/conversations/{chat}/template-options", Ct)))
            .GetProperty("items").EnumerateArray());
        Assert.Equal(followUp.GetProperty("id").GetGuid(), option.GetProperty("templateId").GetGuid());
        using var sent = await WhatsAppAttentionJourney.PostAsync(client, $"/api/platform/whatsapp/conversations/{chat}/templates",
            new { templateId = option.GetProperty("templateId").GetGuid(), variables = new[] { "Ana" } }, Ct);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal("Hola Ana, seguimos tu consulta.", (await WhatsAppAttentionJourney.JsonAsync(sent, Ct)).GetProperty("text").GetString());
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using (response) return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }
}
