using ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormPublicationsTests(ApiFactory factory)
{
    private const string Root = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Publication_check_reads_catalog_formula_fields_and_manual_condition_options(bool calculation)
    {
        var clock = await StartClockAsync(2);
        using var host = CreateHost(new FakeFormChannel(), clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Referencias de publicación");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Productos", [
            new(null, "price", "price", "Precio", FormCatalogFieldType.DecimalNumber, null, false, false, null, null, null),
        ], [("P1", "Caño")]);
        var items = await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Catalogs}/{catalog.Id:D}/items", Ct);
        var optionId = Assert.Single(items.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var source = Guid.NewGuid();
        object dependent = calculation
            ? new
            {
                type = "Calculation",
                label = "Importe",
                required = false,
                calculation = new { tokens = new[] { new { kind = "catalogField", fieldId = source, catalogFieldId = Assert.Single(catalog.Fields).Id } }, decimals = 2 }
            }
            : new
            {
                type = "ShortText",
                label = "Nota",
                required = false,
                visibleIf = new[] { new { fieldId = source, @operator = "in", values = new[] { optionId.ToString("D") } } }
            };
        using var create = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name = "Pedido",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
            {
                new { type = "Choice", label = "Producto", required = true, catalogId = catalog.Id, clientFieldId = source },
                dependent,
            }
            }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await owner.SendAsync(create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var formId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        var check = await CheckAsync(owner, formId);
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        Assert.Empty(check.GetProperty("issues").EnumerateArray());
        using var accepted = await PostPublicationAsync(owner, formId, check.GetProperty("contentHash").GetString()!);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        await RunWorkerIterationAsync(host.Services);
        var detail = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId:D}", Ct);
        Assert.Equal(1, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task File_drafts_work_without_storage_but_publication_requires_it_and_seals_the_size_at_acceptance()
    {
        var clock = await StartClockAsync(2);
        var storage = new SwitchingFileStorage();
        using var host = CreateHost(new FakeFormChannel { ConnectedNumber = true }, clock, fileStorage: storage);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Publicación con foto");
        using var http = client;
        Assert.False(await HasFileStorageAsync(http));
        using var request = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name = "Visita",
                audience = "Both",
                submitLabel = "Enviar",
                questions = new[] { new { type = "Photo", label = "Foto", required = false, minFiles = 1, maxFiles = 2, photoSource = "CameraOnly" } },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var draft = await ReadJsonAsync(created);
        var formId = draft.GetProperty("id").GetGuid();
        var question = Assert.Single(draft.GetProperty("questions").EnumerateArray());
        Assert.True(question.GetProperty("required").GetBoolean());
        Assert.Equal("CameraOnly", question.GetProperty("photoSource").GetString());

        storage.IsConfigured = true;
        Assert.True(await HasFileStorageAsync(http));
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        storage.IsConfigured = false;
        using var check = await http.PostAsync($"{Root}/{formId}/publication-checks", content: null, Ct);
        using var publication = await PostPublicationAsync(http, formId, hash);
        foreach (var response in new[] { check, publication })
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(FormPublicationErrors.FilesUnavailableCode, (await ReadJsonAsync(response)).GetProperty("code").GetString());
        }

        using var set = await http.PutAsJsonAsync(Root + "/settings", new { maxFileMiB = 14, version = 0u }, Ct);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        var version = (await ReadJsonAsync(set)).GetProperty("version").GetUInt32();
        var detail = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(14, detail.GetProperty("maxFileMiB").GetInt32());
        storage.IsConfigured = true;
        using var accepted = await PostPublicationAsync(http, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        using var lower = await http.PutAsJsonAsync(Root + "/settings", new { maxFileMiB = 6, version }, Ct);
        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);

        using var scope = host.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var snapshot = await db.Set<FormVersion>().AsNoTracking().SingleAsync(row => row.DefinitionId == formId, Ct);
        Assert.Equal(14 * FormFileLimits.BytesPerMiB, snapshot.MaxFileBytes);
    }

    private static async Task<bool> HasFileStorageAsync(HttpClient client)
    {
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        return Assert.Single(profile.GetProperty("moduleCapabilities").EnumerateArray(),
            item => item.GetProperty("key").GetString() == "form-files").GetProperty("available").GetBoolean();
    }

    private async Task<FakeTimeProvider> StartClockAsync(int plusMinutes)
    {
        // Siembra los legales con el reloj real antes de cualquier FakeTimeProvider adelantado para que factory y host coincidan.
        await factory.Services.SeedDatabaseAsync(Ct);
        var now = TimeProvider.System.GetUtcNow().AddMinutes(plusMinutes);
        return new FakeTimeProvider(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task An_employee_can_record_a_customer_without_WhatsApp_only_as_themselves()
    {
        var channel = new FakeFormChannel { ConnectedNumber = false };
        using var host = CreateHost(channel, await StartClockAsync(2));
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Carga sin WhatsApp");
        using var owner = client;
        var formId = await CreatePublishableFormAsync(owner, "Visita", "Both");
        var check = await CheckAsync(owner, formId);
        Assert.True(check.GetProperty("appOnly").GetBoolean());
        using var published = await PostPublicationAsync(owner, formId, check.GetProperty("contentHash").GetString()!);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var employee = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, employee, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, Permissions.Forms.RecordsCreate);
        await AccountJourney.AuthorizeAsync(employee, "business", Ct, tenantId);
        var form = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        var versionId = form.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var fieldId = form.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        const string customer = "Cliente de prueba";

        async Task<HttpResponseMessage> SubmitAsync(HttpClient actor)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{formId}/records")
            {
                Content = new MultipartFormDataContent
                {
                    { new StringContent(versionId.ToString("D")), "versionId" },
                    { new StringContent(JsonSerializer.Serialize(new[] { new { fieldId, value = customer } })), "answers" },
                },
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            return await actor.SendAsync(request, Ct);
        }

        using var denied = await FormsTestData.MemberAsync(factory, host, tenantId);
        using var forbidden = await SubmitAsync(denied);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var (otherClient, _, _) = await FormsTestData.BusinessAsync(factory, host, "Otra organización");
        using var outsider = otherClient;
        using var foreign = await SubmitAsync(outsider);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        using var submitted = await SubmitAsync(employee);
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        var recordId = (await ReadJsonAsync(submitted)).GetProperty("recordId").GetGuid();
        var path = $"{Root}/{formId}/own-records/{recordId}";
        using var own = await employee.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        using var notOwn = await owner.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, notOwn.StatusCode);
        using var global = await employee.GetAsync($"{Root}/{formId}/records/{recordId}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, global.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var record = await db.Set<FormRecord>().SingleAsync(row => row.DefinitionId == formId, Ct);
        Assert.Equal(recordId, record.Id);
        Assert.Equal("web", record.Channel);
        Assert.Equal(account.UserId, record.RespondentUserId);
        Assert.Null(record.RespondentContactId);
        var answer = await db.Set<FormRecordValue>().SingleAsync(row => row.RecordId == recordId && row.FieldId == fieldId, Ct);
        Assert.Equal(customer, answer.TextValue);
    }

    [Fact]
    public async Task Without_a_number_it_activates_in_the_app_and_allows_publishing_to_WhatsApp_later()
    {
        var channel = new FakeFormChannel { ConnectedNumber = false };
        using var host = CreateHost(channel, await StartClockAsync(2));
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, host, "Publicación en la app");
        using var owner = client;
        var formId = await CreatePublishableFormAsync(owner, "Visita");
        channel.NextCheck = _ => throw new InvalidOperationException("The app must not check WhatsApp.");

        var draft = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.False(draft.GetProperty("whatsAppConnected").GetBoolean());

        var check = await CheckAsync(owner, formId);
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        Assert.True(check.GetProperty("appOnly").GetBoolean());
        Assert.Contains(check.GetProperty("warnings").EnumerateArray(),
            warning => warning.GetProperty("code").GetString() == "NoConnectedNumber" && !warning.TryGetProperty("fieldId", out _));
        var hash = check.GetProperty("contentHash").GetString()!;
        var key = Guid.NewGuid().ToString("D");
        using var response = await PostPublicationAsync(owner, formId, hash, key);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var receipt = await ReadJsonAsync(response);
        Assert.Equal("Published", receipt.GetProperty("state").GetString());

        using var replay = await PostPublicationAsync(owner, formId, hash, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(receipt.GetProperty("publicationId").GetGuid(), (await ReadJsonAsync(replay)).GetProperty("publicationId").GetGuid());
        Assert.Equal(1, channel.RetirementSignalsOf(formId));

        var detail = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal("Published", detail.GetProperty("publication").GetProperty("state").GetString());
        Assert.Equal(1, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());
        var summary = await owner.GetFromJsonAsync<JsonElement>($"{Root}?sort=-appOnly", Ct);
        var overview = await owner.GetFromJsonAsync<JsonElement>($"{Root}/overview?sort=appOnly", Ct);
        foreach (var listing in new[] { summary, overview })
        {
            var row = Assert.Single(listing.GetProperty("items").EnumerateArray());
            Assert.True(row.GetProperty("canLoad").GetBoolean());
            Assert.True(row.GetProperty("appOnly").GetBoolean());
            Assert.False(row.GetProperty("whatsAppConnected").GetBoolean());
        }

        var lifecycle = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/lifecycle", Ct);
        Assert.True(lifecycle.GetProperty("appOnly").GetBoolean());
        Assert.True(lifecycle.GetProperty("loadsInApp").GetBoolean());
        await RunWorkerIterationAsync(host.Services);
        // La iteración toma lo pendiente de toda la base compartida: se mira solo la publicación de este test.
        Assert.DoesNotContain(receipt.GetProperty("publicationId").GetGuid(), channel.PublishCalls);

        var customersOnly = await CreatePublishableFormAsync(owner, "Visita para clientes", "Customers");
        var customersCheck = await CheckAsync(owner, customersOnly);
        Assert.False(customersCheck.GetProperty("canPublish").GetBoolean());
        using var unavailable = await PostPublicationAsync(owner, customersOnly, customersCheck.GetProperty("contentHash").GetString()!);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal(FormPublicationErrors.ChannelUnavailableCode, (await ReadJsonAsync(unavailable)).GetProperty("code").GetString());

        channel.ConnectedNumber = true;
        channel.NextCheck = _ => StructuredFormCheck.Valid;
        var reconnected = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.True(reconnected.GetProperty("whatsAppConnected").GetBoolean());
        Assert.True((await CheckAsync(owner, formId)).GetProperty("canPublish").GetBoolean());
        using var connected = await PostPublicationAsync(owner, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, connected.StatusCode);
    }

    [Fact]
    public async Task Explicit_app_publication_respects_reactivation_and_rejects_customer_only_drafts()
    {
        var channel = new FakeFormChannel();
        using var host = CreateHost(channel, await StartClockAsync(2));
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Solo en la app");
        using var owner = client;
        var formId = await CreatePublishableFormAsync(owner, "Pedido");
        var draft = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        var version = draft.GetProperty("version").GetUInt32();
        var prefix = draft.GetProperty("prefix").GetString();
        var questions = new[]
        {
            new { fieldId = draft.GetProperty("questions")[0].GetProperty("fieldId").GetGuid(),
                type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
        };
        using var rejected = await owner.PutAsJsonAsync($"{Root}/{formId}/draft",
            new { name = "Pedido", prefix, audience = "Customers", submitLabel = "Enviar", questions, version, appOnly = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(FormDraftErrors.AppOnlyForCustomersCode, (await ReadJsonAsync(rejected)).GetProperty("code").GetString());

        using var updated = await owner.PutAsJsonAsync($"{Root}/{formId}/draft",
            new { name = "Pedido", prefix, audience = "Both", submitLabel = "Enviar", questions, version, appOnly = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.True((await ReadJsonAsync(updated)).GetProperty("appOnly").GetBoolean());
        channel.NextCheck = _ => throw new InvalidOperationException("Publication in the app does not check WhatsApp.");

        var check = await CheckAsync(owner, formId);
        Assert.True(check.GetProperty("appOnly").GetBoolean());
        Assert.True(check.GetProperty("hasConnectedNumber").GetBoolean());
        var hash = check.GetProperty("contentHash").GetString()!;
        using var published = await PostPublicationAsync(owner, formId, hash);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.False((await CheckAsync(owner, formId)).GetProperty("canPublish").GetBoolean());

        await DeactivateAsync(owner, formId);
        using var stale = await PostPublicationAsync(owner, formId, hash);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var reactivated = await PostPublicationAsync(owner, formId, hash, reactivate: true);
        Assert.Equal(HttpStatusCode.OK, reactivated.StatusCode);
        var active = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(JsonValueKind.Null, active.GetProperty("deactivated").ValueKind);
        Assert.True(active.GetProperty("activeVersion").GetProperty("appOnly").GetBoolean());
        Assert.Equal(2, active.GetProperty("activeVersion").GetProperty("number").GetInt32());
        Assert.Contains(FormLifecycleWriter.ReactivatedAuditKey, (await LifecycleAuditsAsync(tenantId, formId)).Select(audit => audit.Key));
        Assert.Empty(channel.PublishCalls);
        Assert.Equal(3, channel.RetirementSignalsOf(formId));
    }

    [Fact]
    public async Task Publication_lifecycle_covers_published_uncertain_backoff_failed_needs_review_and_manual_resolution()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(2);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Ciclo publicación");
        using var http = client;

        var formId = await CreatePublishableFormAsync(http, "Visita a cliente");

        // Número conectado -> publica versión 1 con Published, fija el prefijo y activa la versión.
        channel.ConnectedNumber = true;
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Published,
            RequiresReview: false,
            FlowName: "Visita a cliente · v1 · ab63a1f9",
            ErrorCode: null,
            Issues: []);

        var checkReady = await CheckAsync(http, formId);
        Assert.True(checkReady.GetProperty("canPublish").GetBoolean());
        Assert.Equal(1, checkReady.GetProperty("nextVersionNumber").GetInt32());
        var hash = checkReady.GetProperty("contentHash").GetString()!;

        var pubKey = Guid.NewGuid().ToString("D");
        Guid pub1Id;
        using (var accepted = await PostPublicationAsync(http, formId, hash, pubKey))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            Assert.NotNull(accepted.Headers.Location);
            var body = await ReadJsonAsync(accepted);
            pub1Id = body.GetProperty("publicationId").GetGuid();
            Assert.Equal("Accepted", body.GetProperty("state").GetString());
        }

        // Misma Idempotency-Key repite la misma publicación («Repetir el mismo intento»).
        using (var replayed = await PostPublicationAsync(http, formId, hash, pubKey))
        {
            Assert.Equal(HttpStatusCode.Accepted, replayed.StatusCode);
            Assert.Equal("true", replayed.Headers.GetValues("Idempotent-Replayed").Single());
            Assert.Equal(pub1Id, (await ReadJsonAsync(replayed)).GetProperty("publicationId").GetGuid());
        }

        // Otra publicación mientras la primera sigue abierta -> 409 Forms.Publication.InProgress con el publicationId.
        using (var inProgress = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Conflict, inProgress.StatusCode);
            var problem = await ReadJsonAsync(inProgress);
            Assert.Equal(FormPublicationErrors.InProgressCode, problem.GetProperty("code").GetString());
            Assert.Equal(pub1Id, problem.GetProperty("publicationId").GetGuid());
        }

        await RunWorkerIterationAsync(host.Services);

        var detailAfterV1 = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.True(detailAfterV1.GetProperty("prefixLocked").GetBoolean());
        Assert.Equal(1, detailAfterV1.GetProperty("activeVersion").GetProperty("number").GetInt32());
        Assert.Equal("Published", detailAfterV1.GetProperty("publication").GetProperty("state").GetString());

        // 3. Sin cambios y todas las cuentas con Flow -> NothingToPublish; con una cuenta sin Flow (103) -> permite publicar.
        channel.AccountWithoutFlow = false;
        var checkUnchanged = await CheckAsync(http, formId);
        Assert.False(checkUnchanged.GetProperty("canPublish").GetBoolean());
        Assert.False(checkUnchanged.GetProperty("hasAccountWithoutFlow").GetBoolean());
        using (var nothing = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Conflict, nothing.StatusCode);
            Assert.Equal(FormPublicationErrors.NothingToPublishCode, (await ReadJsonAsync(nothing)).GetProperty("code").GetString());
        }

        // Decisión 103: cuenta sin Flow habilita republicar sin editar; acá probamos Uncertain -> backoff -> NeedsReview -> «Salió».
        channel.AccountWithoutFlow = true;
        var checkMissingAccount = await CheckAsync(http, formId);
        Assert.True(checkMissingAccount.GetProperty("canPublish").GetBoolean());
        Assert.True(checkMissingAccount.GetProperty("hasAccountWithoutFlow").GetBoolean());
        Assert.Equal(2, checkMissingAccount.GetProperty("nextVersionNumber").GetInt32());

        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Visita a cliente · v2 · 11223344",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);

        Guid pub2Id;
        using (var accepted2 = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted2.StatusCode);
            pub2Id = (await ReadJsonAsync(accepted2)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(host.Services);
        Assert.Equal(1, channel.PublishCalls.Count(id => id == pub2Id));
        var pub2Unconfirmed = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{pub2Id}", Ct);
        Assert.Equal("Unconfirmed", pub2Unconfirmed.GetProperty("state").GetString());

        // Espera creciente: a los 10 s (< 15 s) no vuelve a consultar; a los 15 s sí consulta (sin repetir POST) y duplica a 30 s.
        channel.NextGet = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Visita a cliente · v2 · 11223344",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);

        clock.Advance(TimeSpan.FromSeconds(10));
        await RunWorkerIterationAsync(host.Services);
        Assert.DoesNotContain(pub2Id, channel.GetCalls);

        clock.Advance(TimeSpan.FromSeconds(5));
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal(1, channel.GetCalls.Count(id => id == pub2Id));
        Assert.Equal(1, channel.PublishCalls.Count(id => id == pub2Id));

        clock.Advance(TimeSpan.FromSeconds(29));
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal(1, channel.GetCalls.Count(id => id == pub2Id));

        // A los 30 s la verificación devuelve RequiresReview -> NeedsReview.
        channel.NextGet = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: true,
            FlowName: "Visita a cliente · v2 · 11223344",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);
        clock.Advance(TimeSpan.FromSeconds(1));
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal(2, channel.GetCalls.Count(id => id == pub2Id));

        var pub2Review = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{pub2Id}", Ct);
        Assert.Equal("NeedsReview", pub2Review.GetProperty("state").GetString());

        // En NeedsReview no se puede descartar -> 409 NotDiscardable; «Salió» la lleva a Published y activa v2.
        using (var cannotDiscard = await http.PostAsync($"{Root}/{formId}/publications/{pub2Id}/discard", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, cannotDiscard.StatusCode);
            Assert.Equal(FormPublicationErrors.NotDiscardableCode, (await ReadJsonAsync(cannotDiscard)).GetProperty("code").GetString());
        }

        using (var resolvedYes = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{pub2Id}/resolution", new { outcome = "Published" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, resolvedYes.StatusCode);
            Assert.Equal("Published", (await ReadJsonAsync(resolvedYes)).GetProperty("state").GetString());
        }

        Assert.Contains((pub2Id, true), channel.ResolveCalls);
        var detailAfterV2 = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(2, detailAfterV2.GetProperty("activeVersion").GetProperty("number").GetInt32());

        // Repetir resolución fuera de NeedsReview -> 409 NotResolvable.
        using (var secondResolve = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{pub2Id}/resolution", new { outcome = "NotPublished" }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, secondResolve.StatusCode);
            Assert.Equal(FormPublicationErrors.NotResolvableCode, (await ReadJsonAsync(secondResolve)).GetProperty("code").GetString());
        }

        // 4. «No salió» sobre NeedsReview deja Failed y conserva v2 como versión activa; además probamos Failed directo del canal y campana.
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: true,
            FlowName: "Visita a cliente · v3 · 55667788",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);
        Guid pub3Id;
        using (var accepted3 = await PostPublicationAsync(http, formId, hash))
        {
            pub3Id = (await ReadJsonAsync(accepted3)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(host.Services);
        using (var resolvedNo = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{pub3Id}/resolution", new { outcome = "NotPublished" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, resolvedNo.StatusCode);
            Assert.Equal("Failed", (await ReadJsonAsync(resolvedNo)).GetProperty("state").GetString());
        }

        // Fallo directo de Meta con ErrorCode e Issues -> Failed y aviso en la campana solo para quien tiene forms.publish.
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Failed,
            RequiresReview: false,
            FlowName: "Visita a cliente · v4 · 99aabbcc",
            ErrorCode: "WhatsApp.Flow.AccountUnavailable",
            Issues: []);
        Guid pub4Id;
        using (var accepted4 = await PostPublicationAsync(http, formId, hash))
        {
            pub4Id = (await ReadJsonAsync(accepted4)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(host.Services);
        var pub4Failed = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{pub4Id}", Ct);
        Assert.Equal("Failed", pub4Failed.GetProperty("state").GetString());
        Assert.Equal("WhatsApp.Flow.AccountUnavailable", pub4Failed.GetProperty("errorCode").GetString());

        var ownerNotifications = await http.GetFromJsonAsync<JsonElement>("/api/notifications", Ct);
        var failedNotice = ownerNotifications.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == $"formPublicationFailed:{pub4Id:D}");
        Assert.Equal("formPublicationFailed", failedNotice.GetProperty("kind").GetString());
        Assert.Equal("Visita a cliente", failedNotice.GetProperty("params").GetProperty("formName").GetString());
        Assert.Equal("4", failedNotice.GetProperty("params").GetProperty("versionNumber").GetString());
        Assert.Equal($"/org/formularios/{formId:D}", failedNotice.GetProperty("link").GetString());

        // Publicada, resuelta como «Salió», como «No salió» y fallida: cada cierre le pide al canal que mire este formulario.
        Assert.Equal(4, channel.RetirementSignalsOf(formId));

        using var readerOnly = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        var readerNotifications = await readerOnly.GetFromJsonAsync<JsonElement>("/api/notifications", Ct);
        Assert.DoesNotContain(readerNotifications.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("kind").GetString() == "formPublicationFailed");
    }

    [Fact]
    public async Task A_publication_failure_refreshes_the_bell_on_another_replica()
    {
        var channel = new FakeFormChannel
        {
            NextPublish = _ => new StructuredPublicationResult(StructuredPublicationState.Failed, RequiresReview: false,
                FlowName: "Visita · v1", ErrorCode: "WhatsApp.Flow.AccountUnavailable", Issues: []),
        };
        using var publisher = CreateHost(channel, await StartClockAsync(2));
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, publisher, "Campana de publicaciones");
        using var owner = client;
        var formId = await CreatePublishableFormAsync(owner, "Visita");
        var hash = (await CheckAsync(owner, formId)).GetProperty("contentHash").GetString()!;
        using var viewer = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Publish);
        using var stream = await LiveNoticesMultiCopyTests.OpenAsync(viewer);
        using var events = await LiveNoticesMultiCopyTests.ReaderAsync(stream);

        using var accepted = await PostPublicationAsync(owner, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        await RunWorkerIterationAsync(publisher.Services);

        // La aceptación, la preparación y el resultado también actualizan el seguimiento de la publicación.
        var topics = new List<string>();
        for (var index = 0; index < 4; index++)
        {
            Assert.Equal("event: notice", await LiveNoticesMultiCopyTests.LineAsync(events));
            using var notice = await LiveNoticesMultiCopyTests.DataAsync(events);
            Assert.Equal(publicationId, notice.RootElement.GetProperty("id").GetGuid());
            topics.Add(notice.RootElement.GetProperty("topic").GetString()!);
        }
        Assert.Equal(3, topics.Count(topic => topic == "forms"));
        Assert.Single(topics, topic => topic == "notifications");
        var bell = await viewer.GetFromJsonAsync<JsonElement>("/api/notifications", Ct);
        Assert.Contains(bell.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("id").GetString() == $"formPublicationFailed:{publicationId:D}");
    }

    [Theory]
    [InlineData("FormDefinitions")]
    [InlineData("FormVersions")]
    [InlineData(null)]
    public async Task An_accepted_publication_that_cannot_run_signals_once_even_on_redelivery(string? missing)
    {
        var channel = new FakeFormChannel();
        using var publisher = CreateHost(channel, await StartClockAsync(2));
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, publisher, "Cierre de publicación");
        using var http = client;
        var formId = await CreatePublishableFormAsync(http, "Visita");
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        using var accepted = await PostPublicationAsync(http, formId, hash);
        var publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        var actor = await PublicationActorAsync(tenantId, publicationId);
        Assert.Equal(0, channel.RetirementSignalsOf(formId));
        using var worker = publisher.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            if (missing is not null)
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(new MissingPublicationData(missing)));
        }));
        for (var delivery = 0; delivery < 2; delivery++)
        {
            if (missing is null)
            {
                await using var scope = worker.Services.CreateAsyncScope();
                using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
                var service = scope.ServiceProvider.GetRequiredService<IFormPublicationService>();
                Assert.True((await service.RecoverAsync(publicationId, Ct)).IsSuccess);
            }
            else
            {
                Assert.Null(await AsWorkerCopyAsync(worker.Services, actor, service => service.ClaimAsync(publicationId, Ct)));
            }
        }
        var final = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Failed", final.GetProperty("state").GetString());
        Assert.Equal(1, channel.RetirementSignalsOf(formId));
        Assert.Empty(channel.PublishCalls);
    }

    private sealed class MissingPublicationData(string table) : DbCommandInterceptor
    {
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            // Simula la ausencia de la fila leída por el worker sin alterar las claves foráneas.
            if (command.CommandText.Contains($"FROM tenant.\"{table}\"", StringComparison.Ordinal))
                await result.ReadAsync(cancellationToken);
            return result;
        }
    }

    [Fact]
    public async Task Discard_unconfirmed_succeeds_even_after_worker_polls_and_preserves_discard_if_worker_completes_late()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(4);
        using var host = CreateHost(channel, clock);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, host, "Descarte sin 409");
        using var http = client;

        var formId = await CreatePublishableFormAsync(http, "Inspección de obra");
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;

        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Inspección de obra · v1 · 12345678",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);

        Guid pubId;
        using (var accepted = await PostPublicationAsync(http, formId, hash))
        {
            pubId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(host.Services);

        // El worker consulta en el medio (escribe la fila y sube su xmin).
        channel.NextGet = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain,
            RequiresReview: false,
            FlowName: "Inspección de obra · v1 · 12345678",
            ErrorCode: "WhatsApp.Flow.Uncertain",
            Issues: []);
        clock.Advance(TimeSpan.FromSeconds(15));
        await RunWorkerIterationAsync(host.Services);

        // Ahora el worker arranca otra consulta y queda esperando respuesta del canal mientras la persona descarta. Se traba solo la de
        // esta publicación: el worker también toma las de otras clases que corren a la vez sobre la misma base, y esas siguen solas.
        var getEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseGet = new TaskCompletionSource<StructuredPublicationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.NextGetAsync = async id =>
        {
            if (id != pubId) return channel.NextGet(id);
            getEntered.TrySetResult();
            return await releaseGet.Task;
        };

        clock.Advance(TimeSpan.FromSeconds(30));
        var inFlightPoll = RunWorkerIterationAsync(host.Services);
        await getEntered.Task.WaitAsync(Ct);

        using (var discarded = await http.PostAsync($"{Root}/{formId}/publications/{pubId}/discard", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, discarded.StatusCode);
            Assert.Equal("Failed", (await ReadJsonAsync(discarded)).GetProperty("state").GetString());
        }

        // La consulta atrasada termina después del descarte: no revive la publicación ni da error.
        releaseGet.SetResult(new StructuredPublicationResult(
            StructuredPublicationState.Published,
            RequiresReview: false,
            FlowName: "Inspección de obra · v1 · 12345678",
            ErrorCode: null,
            Issues: []));
        await inFlightPoll;

        var finalPub = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{pubId}", Ct);
        Assert.Equal("Failed", finalPub.GetProperty("state").GetString());
        var detail = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("activeVersion").ValueKind);
        Assert.Equal(1, channel.RetirementSignalsOf(formId));

        // Un segundo descarte devuelve 409 NotDiscardable.
        using (var discardAgain = await http.PostAsync($"{Root}/{formId}/publications/{pubId}/discard", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, discardAgain.StatusCode);
            Assert.Equal(FormPublicationErrors.NotDiscardableCode, (await ReadJsonAsync(discardAgain)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Draft_changed_lost_publish_permission_disabled_feature_and_mismatched_key_ring_behave_safely()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(6);
        using var goodHost = CreateHost(channel, clock);
        using var mismatchedRingHost = CreateHost(channel, clock, keyRingReady: false);

        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, goodHost, "Permisos y anillo");
        using var owner = ownerClient;

        var formId = await CreatePublishableFormAsync(owner, "Relevamiento");
        var checkBefore = await CheckAsync(owner, formId);
        var staleHash = checkBefore.GetProperty("contentHash").GetString()!;

        // 1. Cambia el borrador después de comprobar -> 409 Forms.Publication.DraftChanged.
        var currentDetail = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        var q0 = currentDetail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        using (var updated = await owner.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Relevamiento actualizado",
            prefix = currentDetail.GetProperty("prefix").GetString(),
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[] { new { fieldId = q0, type = "ShortText", label = "Cliente", required = true, maxLength = 80 } },
            titles = Array.Empty<object>(),
            version = currentDetail.GetProperty("version").GetUInt32(),
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        }

        using (var stalePublish = await PostPublicationAsync(owner, formId, staleHash))
        {
            Assert.Equal(HttpStatusCode.Conflict, stalePublish.StatusCode);
            Assert.Equal(FormPublicationErrors.DraftChangedCode, (await ReadJsonAsync(stalePublish)).GetProperty("code").GetString());
        }

        // 2. Miembro con forms.publish acepta una publicación, pero pierde forms.publish antes de que corra el worker -> Failed sin tocar Meta.
        var roleId = Guid.Empty;
        var memberClient = goodHost.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var publisher = memberClient;
        var memberAccount = await AccountJourney.RegisterAsync(goodHost, publisher, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, memberAccount.UserId, Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Role.Create("Publicador temporal", null, RoleScope.Organization, null, [Permissions.Forms.Publish]).Value;
                roleId = role.Id;
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        await AccountJourney.AuthorizeAsync(publisher, "business", Ct, tenantId);
        var freshHash = (await CheckAsync(publisher, formId)).GetProperty("contentHash").GetString()!;
        Guid lostPermPubId;
        using (var accepted = await PostPublicationAsync(publisher, formId, freshHash))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            lostPermPubId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        }

        // Quitar forms.publish del rol antes de que el worker tome la publicación.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var role = await db.Set<Role>().SingleAsync(item => item.TenantId == tenantId && item.Id == roleId, token);
                Assert.True(role.Update(role.Name, role.Description, role.Scope, role.CompanyId, [Permissions.Forms.Read]).IsSuccess);
                db.Entry(role).State = EntityState.Modified;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await RunWorkerIterationAsync(goodHost.Services);
        Assert.DoesNotContain(lostPermPubId, channel.PublishCalls);
        var failedNoPerm = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{lostPermPubId}", Ct);
        Assert.Equal("Failed", failedNoPerm.GetProperty("state").GetString());
        Assert.Equal(1, channel.RetirementSignalsOf(formId));

        // 2b. Si quien inició la publicación es dado de baja de la organización antes del worker, RecoverAsync cierra en Failed sin trabar la cola.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var role = await db.Set<Role>().SingleAsync(item => item.TenantId == tenantId && item.Id == roleId, token);
                Assert.True(role.Update(role.Name, role.Description, role.Scope, role.CompanyId, [Permissions.Forms.Publish]).IsSuccess);
                db.Entry(role).State = EntityState.Modified;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        Guid deactivatedMemberPubId;
        using (var acceptedMember = await PostPublicationAsync(publisher, formId, freshHash))
        {
            Assert.Equal(HttpStatusCode.Accepted, acceptedMember.StatusCode);
            deactivatedMemberPubId = (await ReadJsonAsync(acceptedMember)).GetProperty("publicationId").GetGuid();
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var member = await db.Set<Member>().SingleAsync(item => item.TenantId == tenantId && item.Id == memberId, token);
                Assert.True(member.Deactivate().IsSuccess);
                db.Entry(member).State = EntityState.Modified;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await RunWorkerIterationAsync(goodHost.Services);
        Assert.DoesNotContain(deactivatedMemberPubId, channel.PublishCalls);
        var failedDeactivated = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{deactivatedMemberPubId}", Ct);
        Assert.Equal("Failed", failedDeactivated.GetProperty("state").GetString());
        Assert.Equal(2, channel.RetirementSignalsOf(formId));

        // 3. Copia con otro anillo (IKeyRingReadiness = false) y módulo apagado (0069 §5): ninguno toma ni falla la publicación.
        Guid heldPubId;
        using (var acceptedOwner = await PostPublicationAsync(owner, formId, freshHash))
        {
            Assert.Equal(HttpStatusCode.Accepted, acceptedOwner.StatusCode);
            heldPubId = (await ReadJsonAsync(acceptedOwner)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(mismatchedRingHost.Services);
        Assert.DoesNotContain(heldPubId, channel.PublishCalls);
        Assert.Equal("Accepted", (await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{heldPubId}", Ct)).GetProperty("state").GetString());

        // Apagar forms en Plataforma -> el worker del host sano tampoco la toma ni la pasa a Failed; al prenderla, la publica.
        using var platform = FormsTestData.Client(factory);
        var op = await AccountJourney.RegisterAsync(factory, platform, Ct);
        await PlatformOperators.GrantAsync(factory.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        var featuresDoc = await platform.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{tenantId:D}/features", Ct);
        var currentFeatureVersion = featuresDoc.EnumerateArray()
            .Single(row => row.GetProperty("key").GetString() == "forms")
            .GetProperty("version").GetUInt32();

        using var disabledRes = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenantId:D}/features/forms",
            new { enabled = false, source = "Manual", version = currentFeatureVersion, reason = "Apagar temporalmente" }, Ct);
        var disabledVersion = await SavedVersion.ReadAsync(disabledRes, Ct);

        await RunWorkerIterationAsync(goodHost.Services);
        Assert.DoesNotContain(heldPubId, channel.PublishCalls);

        using var reenabledRes = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenantId:D}/features/forms",
            new { enabled = true, source = "Manual", version = disabledVersion, reason = "Reactivar Formularios" }, Ct);
        _ = await SavedVersion.ReadAsync(reenabledRes, Ct);

        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Published,
            RequiresReview: false,
            FlowName: "Relevamiento · v2 · abcd1234",
            ErrorCode: null,
            Issues: []);
        await RunWorkerIterationAsync(goodHost.Services);
        Assert.Contains(heldPubId, channel.PublishCalls);
        Assert.Equal("Published", (await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{heldPubId}", Ct)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Meta_call_counter_enforces_limit_per_organization_across_copies_without_blocking_another_organization()
    {
        var channel = new FakeFormChannel
        {
            NextPublish = _ => new StructuredPublicationResult(
                StructuredPublicationState.Uncertain,
                RequiresReview: false,
                FlowName: "Formulario · v1 · 11112222",
                ErrorCode: "WhatsApp.Flow.Uncertain",
                Issues: []),
            NextGet = _ => new StructuredPublicationResult(
                StructuredPublicationState.Uncertain,
                RequiresReview: false,
                FlowName: "Formulario · v1 · 11112222",
                ErrorCode: "WhatsApp.Flow.Uncertain",
                Issues: []),
        };
        var clock = await StartClockAsync(8);
        using var copyA = CreateHost(channel, clock, metaLimitPerMinute: 2);
        using var copyB = CreateHost(channel, clock, metaLimitPerMinute: 2);

        var (orgAClientOnCopyA, tenantA, _) = await FormsTestData.BusinessAsync(factory, copyA, "Cuota Org A");
        using var clientA1 = orgAClientOnCopyA;
        using var clientA2 = copyB.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var memberA2 = await AccountJourney.RegisterAsync(copyB, clientA2, Ct);
        var memberA2Id = await OrganizationJourney.AddActiveMemberAsync(factory, tenantA, memberA2.UserId, Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantA);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Role.Create("Co-publicador", null, RoleScope.Organization, null, [Permissions.Forms.Publish]).Value;
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.Add(RoleAssignment.Assign(memberA2Id, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AccountJourney.AuthorizeAsync(clientA2, "business", Ct, tenantA);

        var (orgBClient, _, _) = await FormsTestData.BusinessAsync(factory, copyA, "Cuota Org B");
        using var clientB = orgBClient;

        var formA = await CreatePublishableFormAsync(clientA1, "Pedido A");
        var hashA = (await CheckAsync(clientA1, formA)).GetProperty("contentHash").GetString()!;
        Guid pubA;
        using (var res = await PostPublicationAsync(clientA1, formA, hashA))
            pubA = (await ReadJsonAsync(res)).GetProperty("publicationId").GetGuid();

        var formB = await CreatePublishableFormAsync(clientB, "Pedido B");
        var hashB = (await CheckAsync(clientB, formB)).GetProperty("contentHash").GetString()!;
        Guid pubB;
        using (var res = await PostPublicationAsync(clientB, formB, hashB))
            pubB = (await ReadJsonAsync(res)).GetProperty("publicationId").GetGuid();

        await RunWorkerIterationAsync(copyA.Services);

        // 1ª llamada en copia A + 2ª llamada en copia B gastan el tope de 2/min de Org A.
        Assert.Equal(HttpStatusCode.OK, (await clientA1.PostAsync($"{Root}/{formA}/publications/{pubA}/check", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientA2.PostAsync($"{Root}/{formA}/publications/{pubA}/check", null, Ct)).StatusCode);

        // 3ª llamada de Org A -> 429 Forms.Meta.TooManyCalls con Retry-After.
        using (var limited = await clientA1.PostAsync($"{Root}/{formA}/publications/{pubA}/check", null, Ct))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.NotNull(limited.Headers.RetryAfter?.Delta);
            var problem = await ReadJsonAsync(limited);
            Assert.Equal(FormPublicationErrors.MetaTooManyCallsCode, problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("retryAfter").GetInt32() > 0);
        }

        // Org B no se frena por el consumo de Org A.
        Assert.Equal(HttpStatusCode.OK, (await clientB.PostAsync($"{Root}/{formB}/publications/{pubB}/check", null, Ct)).StatusCode);

        // Al minuto siguiente Org A vuelve a tener cupo.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await clientA1.PostAsync($"{Root}/{formA}/publications/{pubA}/check", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Official_preview_enforces_no_store_formcatalogs_read_samples_quota_and_unavailable_states()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(10);
        using var host = CreateHost(channel, clock, metaLimitPerMinute: 3);
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Vista oficial");
        using var owner = ownerClient;

        // Catálogo manual con 25 opciones activas (la primera con '%').
        var catalogItems = Enumerable.Range(1, 25)
            .Select(i => ($"P{i:00}", i == 1 ? "2 4 D 100%" : $"Insumo {i:00}"))
            .ToArray();
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Agroquímicos", catalogItems);

        Guid formId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name = "Aplicación",
                audience = "Employees",
                submitLabel = "Confirmar",
                questions = new object[]
                {
                    new { type = "Choice", label = "Producto", required = true, catalogId = catalog.Id },
                    new { type = "YesNo", label = "¿Terminado?", required = true },
                },
            }),
        })
        {
            createReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var createRes = await owner.SendAsync(createReq, Ct);
            Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
            formId = (await ReadJsonAsync(createRes)).GetProperty("id").GetGuid();
        }

        // Antes de publicar: cualquier versionId responde 404 Forms.Preview.NotAvailable con Cache-Control: no-store.
        using (var unpublished = await owner.GetAsync($"{Root}/{formId}/versions/{Guid.NewGuid()}/preview", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, unpublished.StatusCode);
            Assert.Equal("no-store", unpublished.Headers.CacheControl?.ToString());
            Assert.Equal(FormPublicationErrors.PreviewNotAvailableCode, (await ReadJsonAsync(unpublished)).GetProperty("code").GetString());
        }

        // Publica v1.
        var hash = (await CheckAsync(owner, formId)).GetProperty("contentHash").GetString()!;
        using (var accepted = await PostPublicationAsync(owner, formId, hash))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        await RunWorkerIterationAsync(host.Services);

        var detail = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        var versionId = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var productFieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        // 1. Dueño (con formcatalogs.read) recibe 200 con no-store, las primeras 20 opciones y '%' escapado dos veces.
        using (var okRes = await owner.GetAsync($"{Root}/{formId}/versions/{versionId}/preview", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
            Assert.Equal("no-store", okRes.Headers.CacheControl?.ToString());
            var body = await ReadJsonAsync(okRes);
            var url = body.GetProperty("url").GetString()!;
            Assert.StartsWith("https://business.facebook.com/", url, StringComparison.Ordinal);
            Assert.DoesNotContain("debug", url, StringComparison.OrdinalIgnoreCase);

            Assert.True(channel.PreviewRequests.TryDequeue(out var recordedReq));
            Assert.Equal(20, recordedReq.Samples[productFieldId].Count);
            Assert.Equal("2 4 D 100%", recordedReq.Samples[productFieldId][0].Text);
        }

        // 2. Miembro con solo forms.read (sin formcatalogs.read) abre la vista oficial con 0 opciones de catálogo.
        using var readerOnly = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var readerAccount = await AccountJourney.RegisterAsync(host, readerOnly, Ct);
        var readerMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, readerAccount.UserId, Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Role.Create("Solo lector forms", null, RoleScope.Organization, null, [Permissions.Forms.Read]).Value;
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.Add(RoleAssignment.Assign(readerMemberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AccountJourney.AuthorizeAsync(readerOnly, "business", Ct, tenantId);

        using (var noCatalogPermRes = await readerOnly.GetAsync($"{Root}/{formId}/versions/{versionId}/preview", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, noCatalogPermRes.StatusCode);
            Assert.True(channel.PreviewRequests.TryDequeue(out var withoutSamplesReq));
            Assert.Empty(withoutSamplesReq.Samples);
        }

        // 3. Meta no responde -> 503 WhatsApp.Flow.PreviewUnavailable (consume la 3ª llamada del minuto).
        channel.NextPreview = _ => Result.Failure<StructuredPreview>(WhatsAppErrors.FlowPreviewUnavailable);
        using (var unavailableRes = await owner.GetAsync($"{Root}/{formId}/versions/{versionId}/preview", Ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailableRes.StatusCode);
            Assert.Equal(WhatsAppErrors.FlowPreviewUnavailableCode, (await ReadJsonAsync(unavailableRes)).GetProperty("code").GetString());
        }

        // 4. 4ª llamada en el mismo minuto -> 429 Forms.Meta.TooManyCalls con Retry-After.
        channel.NextPreview = null;
        using (var rateLimitedRes = await owner.GetAsync($"{Root}/{formId}/versions/{versionId}/preview", Ct))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, rateLimitedRes.StatusCode);
            Assert.NotNull(rateLimitedRes.Headers.RetryAfter?.Delta);
            Assert.Equal(FormPublicationErrors.MetaTooManyCallsCode, (await ReadJsonAsync(rateLimitedRes)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Two_actors_at_once_create_one_publication_claim_it_once_keep_the_lease_and_resolve_it_once()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(6);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Dos actores a la vez");
        using var http = client;
        var formId = await CreatePublishableFormAsync(http, "Control de stock");
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;

        // 1. Dos personas tocan «Publicar» a la vez: sale una sola publicación y la otra recibe 409 InProgress con su id.
        var created = await Task.WhenAll(PostPublicationAsync(http, formId, hash), PostPublicationAsync(http, formId, hash));
        Guid publicationId;
        try
        {
            var accepted = Assert.Single(created, response => response.StatusCode == HttpStatusCode.Accepted);
            var rejected = Assert.Single(created, response => response.StatusCode == HttpStatusCode.Conflict);
            publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
            var problem = await ReadJsonAsync(rejected);
            Assert.Equal(FormPublicationErrors.InProgressCode, problem.GetProperty("code").GetString());
            Assert.Equal(publicationId, problem.GetProperty("publicationId").GetGuid());
        }
        finally
        {
            foreach (var response in created) response.Dispose();
        }

        // 2. Dos copias del worker la toman a la vez: una sola la reclama y llama una vez al canal, que tarda (Meta lento). Se traba
        // solo esta publicación: si otra clase deja una lista, la copia que la toma sigue y no espera a release hasta vencer.
        var inChannel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<StructuredPublicationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.NextPublishAsync = request =>
        {
            if (request.PublicationId != publicationId) return Task.FromResult(channel.NextPublish(request));
            inChannel.TrySetResult();
            return release.Task;
        };
        var copies = new[] { RunWorkerIterationAsync(host.Services), RunWorkerIterationAsync(host.Services) };
        await inChannel.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var idle = await Task.WhenAny(copies).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await idle;
        var busy = copies.Single(copy => copy != idle);
        // Solo las llamadas de esta publicación: el worker también toma las de otras clases que corren a la vez sobre la misma base.
        Assert.Equal(1, channel.PublishCalls.Count(id => id == publicationId));

        // 3. Mientras el canal sigue trabajando, el lease se renueva: pasado el plazo original, otra copia no la retoma.
        var firstLease = await LeaseExpiresAtAsync(tenantId, publicationId);
        var lease = firstLease;
        var step = TimeSpan.FromSeconds(5);
        while (clock.GetUtcNow().UtcDateTime <= firstLease.AddSeconds(30))
        {
            lease = await LeaseExpiresAtAsync(tenantId, publicationId);
            for (var wait = 0; lease <= clock.GetUtcNow().UtcDateTime.Add(step) && wait < 100; wait++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Ct);
                lease = await LeaseExpiresAtAsync(tenantId, publicationId);
            }

            Assert.True(lease > clock.GetUtcNow().UtcDateTime.Add(step), "The lease lapsed while the channel was still working.");
            clock.Advance(step);
        }

        Assert.True(lease > firstLease);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal(1, channel.PublishCalls.Count(id => id == publicationId));
        Assert.DoesNotContain(publicationId, channel.GetCalls);

        release.SetResult(new StructuredPublicationResult(StructuredPublicationState.Published, false, "Control de stock · v1 · 00000000", null, []));
        await busy.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var published = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Published", published.GetProperty("state").GetString());

        // 4. Dos personas resuelven a la vez «Salió» y «No salió»: una sola decisión gana, la versión activa la acompaña y la que
        // pierde no llega al canal. Mientras el canal aplica «Salió» (en su propia transacción, antes que Formularios), «No salió»
        // responde 409 sin tocar los bindings: si no, el canal quedaría publicado con la publicación cerrada como fallida.
        channel.NextPublishAsync = null;
        channel.AccountWithoutFlow = true;
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Uncertain, RequiresReview: true, "Control de stock · v2 · 00000000", "WhatsApp.Flow.Uncertain", []);
        Guid reviewId;
        using (var accepted = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            reviewId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        }

        await RunWorkerIterationAsync(host.Services);
        var inResolve = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolveRelease = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.NextResolveAsync = (id, _) =>
        {
            if (id != reviewId || !inResolve.TrySetResult()) return Task.FromResult(Result.Success());
            return resolveRelease.Task;
        };
        var salio = http.PostAsJsonAsync($"{Root}/{formId}/publications/{reviewId}/resolution", new { outcome = "Published" }, Ct);
        try
        {
            await inResolve.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
            using var noSalio = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{reviewId}/resolution",
                new { outcome = "NotPublished" }, Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Equal(HttpStatusCode.Conflict, noSalio.StatusCode);
            Assert.Equal(FormPublicationErrors.NotResolvableCode, (await ReadJsonAsync(noSalio)).GetProperty("code").GetString());
        }
        finally
        {
            resolveRelease.TrySetResult(Result.Success());
        }

        using (var won = await salio.WaitAsync(TimeSpan.FromSeconds(30), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, won.StatusCode);
            Assert.Equal("Published", (await ReadJsonAsync(won)).GetProperty("state").GetString());
        }

        Assert.Equal([(reviewId, true)], channel.ResolveCalls.Where(call => call.PublicationId == reviewId));
        var detail = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(2, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());
        var stored = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{reviewId}", Ct);
        Assert.Equal("Published", stored.GetProperty("state").GetString());
    }

    [Theory]
    [InlineData("Preparing", false)]
    [InlineData("Preparing", true)]
    [InlineData("Unconfirmed", true)]
    public async Task Revoking_publish_before_recovery_blocks_the_first_send_but_allows_reconciliation(string initialState, bool alreadySent)
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(8);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Relevo de publicación");
        using var owner = client;
        var formId = await CreatePublishableFormAsync(owner, "Visita");
        using var publisher = await FormsTestData.MemberAsync(factory, host, tenantId, Permissions.Forms.Read, Permissions.Forms.Publish);
        var hash = (await CheckAsync(publisher, formId)).GetProperty("contentHash").GetString()!;
        using var accepted = await PostPublicationAsync(publisher, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        var path = $"{Root}/{formId}/publications/{id}";
        var runner = host.Services.GetRequiredService<IFormPublicationRunner>();
        if (initialState == "Unconfirmed")
        {
            channel.NextPublish = _ => new StructuredPublicationResult(StructuredPublicationState.Uncertain,
                false, "Flow · v1 · 00000000", "WhatsApp.Flow.Uncertain", []);
            await runner.RunAsync(id, Ct);
            Assert.Equal(id, Assert.Single(channel.PublishCalls));
        }
        else
        {
            // La primera copia confirmó Preparing pero se detuvo sin guardar el resultado.
            var actor = await PublicationActorAsync(tenantId, id);
            var claim = await AsWorkerCopyAsync(host.Services, actor, service => service.ClaimAsync(id, Ct));
            Assert.NotNull(claim);
            Assert.False(claim.IsCheckOnly);
            Assert.Empty(channel.PublishCalls);
            if (alreadySent)
                await channel.PublishAsync(new StructuredPublicationRequest(id, claim.Version!), Ct);
            else
                channel.NextGet = _ => new StructuredPublicationResult(StructuredPublicationState.Failed,
                    false, null, WhatsAppErrors.FlowProviderRejectedCode, []);
        }

        Assert.Empty(channel.GetCalls);
        var before = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(initialState, before.GetProperty("state").GetString());

        // La organización sólo tiene un rol no sistémico, el del publicador. Conserva lectura y membresía.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var role = await db.Set<Role>().SingleAsync(r => r.TenantId == tenantId && !r.IsSystemRole, token);
                Assert.Contains(Permissions.Forms.Publish, role.Permissions);
                Assert.True(role.Update(role.Name, role.Description, role.Scope, role.CompanyId, [Permissions.Forms.Read]).IsSuccess);
                db.Entry(role).State = EntityState.Modified;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        using var denied = await publisher.PostAsync($"{Root}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var readable = await publisher.GetAsync($"{Root}/{formId}", Ct);
        Assert.Equal(HttpStatusCode.OK, readable.StatusCode);

        clock.Advance(initialState == "Unconfirmed" ? TimeSpan.FromSeconds(15)
            : await LeaseExpiresAtAsync(tenantId, id) - clock.GetUtcNow().UtcDateTime + TimeSpan.FromSeconds(1));
        await runner.RunAsync(id, Ct);
        var after = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(id, Assert.Single(channel.GetCalls));
        if (alreadySent)
        {
            Assert.Equal(id, Assert.Single(channel.PublishCalls));
            Assert.Equal("Published", after.GetProperty("state").GetString());
        }
        else
        {
            Assert.Empty(channel.PublishCalls);
            Assert.Equal("Failed", after.GetProperty("state").GetString());
        }
    }

    [Fact]
    public async Task A_copy_that_lost_the_lease_cannot_overwrite_the_outcome_of_the_copy_that_reclaimed_it()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(8);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Lease perdido");
        using var http = client;
        var formId = await CreatePublishableFormAsync(http, "Recepción de mercadería");
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        Guid publicationId;
        using (var accepted = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        }

        // 1. La primera copia la reclama y, mientras Meta responde, su lease vence sin que lo note: la segunda copia la retoma.
        var actor = await PublicationActorAsync(tenantId, publicationId);
        var first = await AsWorkerCopyAsync(host.Services, actor, service => service.ClaimAsync(publicationId, Ct));
        Assert.NotNull(first);
        clock.Advance(first.LeaseExpiresAtUtc - clock.GetUtcNow().UtcDateTime + TimeSpan.FromSeconds(1));
        var second = await AsWorkerCopyAsync(host.Services, actor, service => service.ClaimAsync(publicationId, Ct));
        Assert.NotNull(second);
        Assert.True(second.LeaseExpiresAtUtc > first.LeaseExpiresAtUtc);

        // 2. El resultado atrasado de la primera no pisa nada: la publicación sigue abierta y el trabajo, de la segunda.
        var stale = await AsWorkerCopyAsync(host.Services, actor, service => service.CompleteAsync(publicationId, first.LeaseExpiresAtUtc,
            new StructuredPublicationResult(StructuredPublicationState.Failed, false, "Recepción de mercadería · v1 · 00000000",
                "WhatsApp.Flow.Rejected", []), Ct));
        Assert.False(stale);
        var open = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Preparing", open.GetProperty("state").GetString());
        Assert.Equal(second.LeaseExpiresAtUtc, await LeaseExpiresAtAsync(tenantId, publicationId));

        // 3. El de la segunda, que tiene el reclamo, se aplica: queda publicada con la versión activa.
        var current = await AsWorkerCopyAsync(host.Services, actor, service => service.CompleteAsync(publicationId, second.LeaseExpiresAtUtc,
            new StructuredPublicationResult(StructuredPublicationState.Published, false, "Recepción de mercadería · v1 · 00000000", null, []),
            Ct));
        Assert.True(current);
        var published = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Published", published.GetProperty("state").GetString());
        var detail = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(1, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task Consulting_while_a_worker_copy_holds_the_lease_leaves_the_publication_and_its_claim_to_that_copy()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(12);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Consulta con lease");
        using var http = client;
        var formId = await CreatePublishableFormAsync(http, "Pedidos de muestras");
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        Guid publicationId;
        using (var accepted = await PostPublicationAsync(http, formId, hash))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        }

        // 1. Una copia del worker la reclama y está armando el Flow: Meta todavía no sabe si salió.
        var actor = await PublicationActorAsync(tenantId, publicationId);
        var claimed = await AsWorkerCopyAsync(host.Services, actor, service => service.ClaimAsync(publicationId, Ct));
        Assert.NotNull(claimed);
        var normal = channel.NextGet;
        channel.NextGet = id => id == publicationId
            ? new StructuredPublicationResult(StructuredPublicationState.Uncertain, RequiresReview: false,
                FlowName: "Pedidos de muestras · v1 · 00000000", ErrorCode: "WhatsApp.Flow.Uncertain", Issues: [])
            : normal(id);

        // 2. «Consultar» de una persona no la pasa a «Sin confirmar» ni le saca el reclamo a esa copia.
        using (var consulted = await http.PostAsync($"{Root}/{formId}/publications/{publicationId}/check", null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, consulted.StatusCode);
            Assert.Equal("Preparing", (await ReadJsonAsync(consulted)).GetProperty("state").GetString());
        }
        Assert.Equal(claimed.LeaseExpiresAtUtc, await LeaseExpiresAtAsync(tenantId, publicationId));

        // 3. El cierre de la copia que la tiene se aplica: queda publicada.
        var completed = await AsWorkerCopyAsync(host.Services, actor, service => service.CompleteAsync(publicationId,
            claimed.LeaseExpiresAtUtc, new StructuredPublicationResult(StructuredPublicationState.Published, false,
                "Pedidos de muestras · v1 · 00000000", null, []), Ct));
        Assert.True(completed);
        var published = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Published", published.GetProperty("state").GetString());
    }

    /// <summary>El actor con el que el worker entra a la publicación, armado desde su fila de trabajo como lo hace el descubrimiento.</summary>
    [Fact]
    public async Task Reactivating_publishes_an_unchanged_draft_stays_deactivated_until_confirmed_and_continues_the_numbering()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(6);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Reactivar");
        using var http = client;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Relevamiento", "REL", 12,
            clock.GetUtcNow().UtcDateTime.AddDays(-1));
        await DeactivateAsync(http, formId);

        // Sin cambios en el borrador NothingToPublish no aplica, porque los Flows viejos no se recuperan: publicar es reactivar.
        var check = await CheckAsync(http, formId);
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        Assert.Equal(2, check.GetProperty("nextVersionNumber").GetInt32());
        Assert.Equal("REL-000013", check.GetProperty("nextRecordNumber").GetString());
        var hash = check.GetProperty("contentHash").GetString()!;

        // Si no sale, sigue dado de baja.
        channel.NextPublish = _ => new(StructuredPublicationState.Failed, false, "Relevamiento · v2 · 0a0b0c0d",
            "WhatsApp.Flow.AccountUnavailable", []);
        var failedId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("Failed", await PublicationStateAsync(http, formId, failedId));
        await AssertDeactivatedAsync(http, tenantId, formId);

        // Sin confirmar, sigue dado de baja, y «Descartar esta publicación» (225) lo deja así.
        channel.NextPublish = _ => new(StructuredPublicationState.Uncertain, false, "Relevamiento · v3 · 1a1b1c1d",
            "WhatsApp.Flow.Uncertain", []);
        var unconfirmedId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("Unconfirmed", await PublicationStateAsync(http, formId, unconfirmedId));
        await AssertDeactivatedAsync(http, tenantId, formId);
        using (var discarded = await http.PostAsync($"{Root}/{formId}/publications/{unconfirmedId}/discard", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, discarded.StatusCode);
        }

        await AssertDeactivatedAsync(http, tenantId, formId);

        // Con la versión confirmada se reactiva: la misma UoW que la activa limpia la baja y la audita, y la numeración sigue.
        channel.NextPublish = _ => new(StructuredPublicationState.Published, false, "Relevamiento · v4 · 2a2b2c2d", null, []);
        var publishedId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("Published", await PublicationStateAsync(http, formId, publishedId));
        await AssertReactivatedAsync(http, tenantId, formId, ownerId, activeVersionNumber: 4, lastRecordNumber: 12);

        var after = await CheckAsync(http, formId);
        Assert.False(after.GetProperty("canPublish").GetBoolean());
        Assert.Equal("REL-000013", after.GetProperty("nextRecordNumber").GetString());
        using var nothing = await PostPublicationAsync(http, formId, hash);
        Assert.Equal(FormPublicationErrors.NothingToPublishCode, (await ReadJsonAsync(nothing)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Salio_confirms_a_reactivation_and_no_salio_keeps_the_form_deactivated()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(8);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Reactivar con Salió");
        using var http = client;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 3,
            clock.GetUtcNow().UtcDateTime.AddDays(-1));
        await DeactivateAsync(http, formId);
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        channel.NextPublish = _ => new(StructuredPublicationState.Uncertain, RequiresReview: true, "Visitas · v2 · 3a3b3c3d",
            "WhatsApp.Flow.Uncertain", []);

        // «No salió» la deja dada de baja.
        var notPublishedId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("NeedsReview", await PublicationStateAsync(http, formId, notPublishedId));
        await AssertDeactivatedAsync(http, tenantId, formId);
        using (var no = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{notPublishedId}/resolution",
            new { outcome = "NotPublished" }, Ct))
        {
            Assert.Equal("Failed", (await ReadJsonAsync(no)).GetProperty("state").GetString());
        }

        await AssertDeactivatedAsync(http, tenantId, formId);

        // «Salió» también la confirma: activa la versión, limpia la baja y registra la reactivación.
        var publishedId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("NeedsReview", await PublicationStateAsync(http, formId, publishedId));
        await AssertDeactivatedAsync(http, tenantId, formId);
        using (var yes = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{publishedId}/resolution",
            new { outcome = "Published" }, Ct))
        {
            Assert.Equal("Published", (await ReadJsonAsync(yes)).GetProperty("state").GetString());
        }

        await AssertReactivatedAsync(http, tenantId, formId, ownerId, activeVersionNumber: 3, lastRecordNumber: 3);
        Assert.Equal("VIS-000004", (await CheckAsync(http, formId)).GetProperty("nextRecordNumber").GetString());
    }

    /// <summary>
    /// KAN-678 (revisión del #75): el lugar de la resolución se pierde justo después de que el canal guardó «Salió». Formularios
    /// igual cierra la publicación con quien decidió: cortarla ahí la dejaría en revisión con el canal ya publicado.
    /// </summary>
    [Fact]
    public async Task A_resolution_that_loses_its_place_after_the_channel_decided_still_closes_with_its_author()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(10);
        using var slots = new LosableResolutionSlots();
        using var host = CreateHost(channel, clock, resolutionSlots: slots);
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Lugar perdido al resolver");
        using var http = client;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Rondas", "RON", 3,
            clock.GetUtcNow().UtcDateTime.AddDays(-1));
        await DeactivateAsync(http, formId);
        var hash = (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        channel.NextPublish = _ => new(StructuredPublicationState.Uncertain, RequiresReview: true, "Rondas · v2 · 3a3b3c3d",
            "WhatsApp.Flow.Uncertain", []);
        var publicationId = await ReactivateAsync(http, formId, hash);
        await RunWorkerIterationAsync(host.Services);
        Assert.Equal("NeedsReview", await PublicationStateAsync(http, formId, publicationId));

        channel.NextResolveAsync = async (id, _) =>
        {
            if (id == publicationId) await slots.LoseAsync();
            return Result.Success();
        };
        using (var yes = await http.PostAsJsonAsync($"{Root}/{formId}/publications/{publicationId}/resolution",
            new { outcome = "Published" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, yes.StatusCode);
            Assert.Equal("Published", (await ReadJsonAsync(yes)).GetProperty("state").GetString());
        }

        Assert.True(slots.Lost);
        Assert.Equal(ownerId, await ResolvedByAsync(tenantId, publicationId));
    }

    /// <summary>
    /// Revisión de la E17 (decisión del usuario del 2026-12-07): Beto tiene abierto el diálogo de un formulario activo y Ana lo da de
    /// baja. Publicar sin saber que reactiva es un conflicto y no deshace la baja; el chequeo dice que reactiva, y con eso se reactiva.
    /// Al revés también: pedir reactivar uno que alguien ya reactivó es un conflicto.
    /// </summary>
    [Fact]
    public async Task Publishing_without_knowing_it_reactivates_is_a_conflict_and_keeps_the_deactivation()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(10);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Baja con el editor abierto");
        using var beto = client;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita a cliente", "VIS", 2,
            clock.GetUtcNow().UtcDateTime.AddDays(-1));

        // Beto abre el diálogo con el formulario activo: publicar no reactiva.
        var opened = await CheckAsync(beto, formId);
        Assert.False(opened.GetProperty("reactivates").GetBoolean());
        var hash = opened.GetProperty("contentHash").GetString()!;

        // Ana lo da de baja desde la lista; el editor de Beto no se entera.
        using (var ana = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Publish))
        {
            await DeactivateAsync(ana, formId);
        }

        // Sin el campo o con false, y también con una clave que después se repite: 409 común, sigue de baja y no se crea nada.
        var key = Guid.NewGuid().ToString("D");
        foreach (var (reactivate, idempotencyKey) in new (bool?, string?)[] { (null, null), (false, key) })
        {
            using var conflict = await PostPublicationAsync(beto, formId, hash, idempotencyKey, reactivate);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal("General.ConcurrencyConflict", (await ReadJsonAsync(conflict)).GetProperty("code").GetString());
        }

        Assert.Equal((1, 1), await VersionsAndPublicationsAsync(tenantId, formId));
        await AssertDeactivatedAsync(beto, tenantId, formId);

        // La pantalla recarga y el chequeo dice que reactiva; con eso se reactiva, también con la misma clave, que el 409 no guardó.
        var reloaded = await CheckAsync(beto, formId);
        Assert.True(reloaded.GetProperty("reactivates").GetBoolean());
        Assert.True(reloaded.GetProperty("canPublish").GetBoolean());
        channel.NextPublish = _ => new(StructuredPublicationState.Published, false, "Visita a cliente · v2 · 4a4b4c4d", null, []);
        using (var accepted = await PostPublicationAsync(beto, formId, hash, key, reactivate: true))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        await RunWorkerIterationAsync(host.Services);
        await AssertReactivatedAsync(beto, tenantId, formId, ownerId, activeVersionNumber: 2, lastRecordNumber: 2);

        // Ya activo: el chequeo dice que no reactiva, y pedir reactivarlo es un conflicto, antes que NothingToPublish.
        Assert.False((await CheckAsync(beto, formId)).GetProperty("reactivates").GetBoolean());
        using (var stale = await PostPublicationAsync(beto, formId, hash, reactivate: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Equal("General.ConcurrencyConflict", (await ReadJsonAsync(stale)).GetProperty("code").GetString());
        }

        Assert.Equal((2, 2), await VersionsAndPublicationsAsync(tenantId, formId));
    }

    private static async Task DeactivateAsync(HttpClient client, Guid formId)
    {
        using var response = await client.PostAsync($"{Root}/{formId}/deactivation", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Publicar un formulario dado de baja sabiendo que lo reactiva (<c>reactivate: true</c>), como lo manda «Reactivar».</summary>
    private static async Task<Guid> ReactivateAsync(HttpClient client, Guid formId, string contentHash)
    {
        using var accepted = await PostPublicationAsync(client, formId, contentHash, reactivate: true);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        return (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
    }

    private async Task<(int Versions, int Publications)> VersionsAndPublicationsAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.Set<FormVersion>().CountAsync(row => row.DefinitionId == formId, Ct),
            await db.Set<FormPublication>().CountAsync(row => row.DefinitionId == formId, Ct));
    }

    private static async Task<string?> PublicationStateAsync(HttpClient client, Guid formId, Guid publicationId) =>
        (await client.GetFromJsonAsync<JsonElement>($"{Root}/{formId}/publications/{publicationId}", Ct)).GetProperty("state").GetString();

    private async Task AssertDeactivatedAsync(HttpClient client, Guid tenantId, Guid formId)
    {
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(JsonValueKind.Object, detail.GetProperty("deactivated").ValueKind);
        Assert.Equal(1, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());
        Assert.NotNull((await FormStateAsync(tenantId, formId)).DeactivatedAtUtc);
        Assert.DoesNotContain(FormLifecycleWriter.ReactivatedAuditKey, (await LifecycleAuditsAsync(tenantId, formId)).Select(audit => audit.Key));
    }

    private async Task AssertReactivatedAsync(HttpClient client, Guid tenantId, Guid formId, Guid ownerId, int activeVersionNumber,
        int lastRecordNumber)
    {
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("deactivated").ValueKind);
        Assert.Equal(activeVersionNumber, detail.GetProperty("activeVersion").GetProperty("number").GetInt32());

        var state = await FormStateAsync(tenantId, formId);
        Assert.Null(state.DeactivatedAtUtc);
        Assert.Null(state.DeactivatedByUserId);
        Assert.Equal(lastRecordNumber, state.LastRecordNumber);

        var audits = await LifecycleAuditsAsync(tenantId, formId);
        Assert.Equal([FormLifecycleWriter.DeactivatedAuditKey, FormLifecycleWriter.ReactivatedAuditKey],
            audits.Select(audit => audit.Key).Order(StringComparer.Ordinal));
        Assert.Equal(ownerId, audits.Single(audit => audit.Key == FormLifecycleWriter.ReactivatedAuditKey).ActorId);
    }

    private async Task<FormDefinitionState> FormStateAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormDefinitionState>().AsNoTracking()
            .SingleAsync(row => row.DefinitionId == formId, Ct);
    }

    // La baja y la reactivación las registra el servicio, con una sola clave, que es la variante del resumen de auditoría.
    private async Task<(string Key, Guid? ActorId)[]> LifecycleAuditsAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var entries = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>().AsNoTracking()
            .Where(row => row.EntityType == nameof(FormDefinition) && row.EntityId == formId && row.Action == AuditAction.Updated)
            .ToListAsync(Ct);
        return [.. entries.SelectMany(entry =>
        {
            using var changes = JsonDocument.Parse(entry.Changes);
            return changes.RootElement.EnumerateObject()
                .Where(change => change.Name is FormLifecycleWriter.DeactivatedAuditKey or FormLifecycleWriter.ReactivatedAuditKey)
                .Select(change => (change.Name, entry.ActorId)).ToArray();
        })];
    }

    private async Task<ExecutionActor> PublicationActorAsync(Guid tenantId, Guid publicationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var work = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormPublicationWork>().AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        return new ExecutionActor(work.ActorUserId, Access.Business, work.TenantId, work.Culture, work.TimeZoneId)
        {
            TenantKind = TenantKind.Business,
        };
    }

    /// <summary>Una copia del worker: su propio scope, con el actor revalidado y adentro, como en cada vuelta.</summary>
    private static async Task<T> AsWorkerCopyAsync<T>(IServiceProvider services, ExecutionActor actor,
        Func<IFormPublicationService, Task<Result<T>>> call)
    {
        await using var scope = services.CreateAsyncScope();
        var revalidated = await scope.ServiceProvider.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(revalidated.IsSuccess);
        using var entered = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>().Enter(revalidated.Value);
        var result = await call(scope.ServiceProvider.GetRequiredService<IFormPublicationService>());
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private async Task<DateTime> LeaseExpiresAtAsync(Guid tenantId, Guid publicationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var work = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormPublicationWork>().AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(FormPublicationWorkStatus.Running, work.Status);
        return work.LeaseExpiresAtUtc!.Value;
    }

    private async Task<Guid?> ResolvedByAsync(Guid tenantId, Guid publicationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormPublication>().AsNoTracking()
            .Where(row => row.Id == publicationId).Select(row => row.ResolvedByUserId).SingleAsync(Ct);
    }

    private WebApplicationFactory<Program> CreateHost(
        FakeFormChannel channel,
        TimeProvider clock,
        bool keyRingReady = true,
        int metaLimitPerMinute = 20,
        IFileStorageStatus? fileStorage = null,
        LosableResolutionSlots? resolutionSlots = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:MetaCalls:PerOrganizationPerMinute",
                metaLimitPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStructuredFormChannel>();
                services.AddScoped<IStructuredFormChannel>(_ => channel);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
                if (fileStorage is not null) services.AddSingleton(fileStorage);
                if (resolutionSlots is not null) services.AddSingleton<IExclusiveSlots>(resolutionSlots);
                if (!keyRingReady)
                {
                    services.AddSingleton<IKeyRingReadiness>(new FixedKeyRingReadiness(false));
                }
            });
        });

    internal sealed class SwitchingFileStorage : IFileStorageStatus
    {
        public bool IsConfigured { get; set; }
    }

    /// <summary>Los lugares de esta prueba, siempre libres; el de una resolución se pierde cuando la prueba lo pide.</summary>
    internal sealed class LosableResolutionSlots : IExclusiveSlots, IDisposable
    {
        private readonly CancellationTokenSource _lost = new();

        internal bool Lost => _lost.IsCancellationRequested;

        internal Task LoseAsync() => _lost.CancelAsync();

        public void Dispose() => _lost.Dispose();

        public Task<IExclusiveSlot?> TryTakeAsync(string scope, Guid holderId, CancellationToken cancellationToken) =>
            Task.FromResult<IExclusiveSlot?>(new Slot(scope == "form-publication-resolution" ? _lost.Token : CancellationToken.None));

        private sealed class Slot(CancellationToken lost) : IExclusiveSlot
        {
            public bool IsLeaseLost => lost.IsCancellationRequested;

            public CancellationToken LeaseLost => lost;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    // Cada aviso pertenece a la publicación aceptada por el escenario. Otra organización de la colección
    // puede tener verificaciones pendientes que requieren su propio cliente de Flows.
    internal static async Task RunPublicationAsync(IServiceProvider services, HttpResponseMessage accepted)
    {
        var publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        await RunPublicationAsync(services, publicationId);
    }

    internal static Task RunPublicationAsync(IServiceProvider services, Guid publicationId) =>
        services.GetRequiredService<IFormPublicationRunner>().RunAsync(publicationId, Ct);

    private static async Task RunWorkerIterationAsync(IServiceProvider services)
    {
        IReadOnlyList<Guid> ready;
        await using (var discovery = services.CreateAsyncScope())
        {
            var nowUtc = discovery.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            // Este doble hace de consumidor de los avisos existentes, no de rescate de avisos perdidos.
            var repository = Assert.IsType<FormPublicationRepository>(discovery.ServiceProvider.GetRequiredService<IFormPublicationRepository>());
            ready = await repository.ReadyWorks(nowUtc, nowUtc)
                .OrderBy(work => work.NextCheckAtUtc ?? DateTime.MinValue).ThenBy(work => work.Id)
                .Take(10).Select(work => work.Id).ToArrayAsync(Ct);
        }

        var runner = services.GetRequiredService<IFormPublicationRunner>();
        foreach (var publicationId in ready)
        {
            await runner.RunAsync(publicationId, Ct);
        }
    }

    [Fact]
    public async Task Saving_the_draft_waits_for_a_first_publication_that_fixes_the_prefix_and_then_rejects_the_change()
    {
        var channel = new FakeFormChannel();
        var clock = await StartClockAsync(2);
        using var host = CreateHost(channel, clock);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Prefijo en carrera");
        using var http = client;
        var formId = await CreatePublishableFormAsync(http, "Relevamiento");
        var detail = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);

        // La activación de la primera versión tiene la fila del estado y fijó el prefijo, todavía sin confirmar.
        var (connection, activation) = await FormsTestData.HoldFormStateAsync(factory, tenantId, formId, fixPrefix: true);
        await using var _ = connection;
        await using var __ = activation;

        var save = http.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Relevamiento",
            prefix = "OTRO",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new
                {
                    fieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid(),
                    type = "ShortText", label = "Cliente", required = true, maxLength = 80,
                },
            },
            titles = Array.Empty<object>(),
            version = detail.GetProperty("version").GetUInt32(),
        }, Ct);

        // El guardado espera esa fila en lugar de leer el prefijo libre y cambiarlo mientras la publicación lo fija.
        var waiting = FormsTestData.WaitForFormStateWaiterAsync(factory);
        Assert.Same(waiting, await Task.WhenAny(save, waiting));
        await waiting;
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        Assert.False(save.IsCompleted);
        await activation.CommitAsync(Ct);

        using var saved = await save;
        Assert.Equal(HttpStatusCode.Conflict, saved.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixLockedCode, (await ReadJsonAsync(saved)).GetProperty("code").GetString());
        var after = await http.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(detail.GetProperty("prefix").GetString(), after.GetProperty("prefix").GetString());
    }

    private static async Task<Guid> CreatePublishableFormAsync(HttpClient client, string name, string audience = "Both")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name,
                audience,
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> CheckAsync(HttpClient client, Guid formId)
    {
        using var response = await client.PostAsync($"{Root}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    /// <summary>Sin <paramref name="reactivate"/>, el cuerpo no lleva el campo, como un cliente de antes de la revisión de la E17.</summary>
    private static async Task<HttpResponseMessage> PostPublicationAsync(HttpClient client, Guid formId, string contentHash,
        string? idempotencyKey = null, bool? reactivate = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{formId}/publications")
        {
            Content = reactivate is { } value
                ? JsonContent.Create(new { contentHash, reactivate = value })
                : JsonContent.Create(new { contentHash }),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return doc.RootElement.Clone();
    }

    private sealed class FixedKeyRingReadiness(bool matches) : IKeyRingReadiness
    {
        public Task<bool> MatchesAsync(CancellationToken ct) => Task.FromResult(matches);
    }

    internal sealed class FakeFormChannel : IStructuredFormChannel
    {
        public bool IsAvailable { get; set; } = true;
        public bool ConnectedNumber { get; set; } = true;
        public bool AccountWithoutFlow { get; set; }
        public Func<StructuredFormVersion, StructuredFormCheck> NextCheck { get; set; } = _ => StructuredFormCheck.Valid;
        public Func<StructuredPublicationRequest, StructuredPublicationResult> NextPublish { get; set; } =
            _ => new(StructuredPublicationState.Published, false, "Flow · v1 · 00000000", null, []);
        public Func<Guid, StructuredPublicationResult> NextGet { get; set; } =
            _ => new(StructuredPublicationState.Published, false, "Flow · v1 · 00000000", null, []);
        public Func<Guid, Task<StructuredPublicationResult>>? NextGetAsync { get; set; }
        public Func<StructuredPublicationRequest, Task<StructuredPublicationResult>>? NextPublishAsync { get; set; }
        public Func<StructuredPreviewRequest, Result<StructuredPreview>>? NextPreview { get; set; }

        public ConcurrentQueue<Guid> PublishCalls { get; } = new();
        public ConcurrentQueue<Guid> GetCalls { get; } = new();
        public ConcurrentQueue<(Guid PublicationId, bool Published)> ResolveCalls { get; } = new();
        public ConcurrentQueue<StructuredPreviewRequest> PreviewRequests { get; } = new();

        public Task<bool> HasConnectedNumberAsync(CancellationToken ct) => Task.FromResult(ConnectedNumber);

        public Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct) => Task.FromResult(AccountWithoutFlow);

        public StructuredFormCheck Check(StructuredFormVersion version) => NextCheck(version);

        public Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct)
        {
            PublishCalls.Enqueue(request.PublicationId);
            return NextPublishAsync is not null ? NextPublishAsync(request) : Task.FromResult(NextPublish(request));
        }

        public Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct)
        {
            GetCalls.Enqueue(publicationId);
            return NextGetAsync is not null ? NextGetAsync(publicationId) : Task.FromResult(NextGet(publicationId));
        }

        public Func<Guid, bool, Task<Result>>? NextResolveAsync { get; set; }

        public Task StageDiscardAsync(Guid publicationId, CancellationToken ct) => Task.CompletedTask;

        public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct)
        {
            ResolveCalls.Enqueue((publicationId, published));
            return NextResolveAsync is not null ? NextResolveAsync(publicationId, published) : Task.FromResult(Result.Success());
        }

        public Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct)
        {
            PreviewRequests.Enqueue(request);
            if (NextPreview is not null) return Task.FromResult(NextPreview(request));

            var url = WhatsAppFlowPreviewLinkBuilder.Build(
                "https://business.facebook.com/wa/manage/flows/99887766/preview/?token=preview-token",
                request.Version,
                fieldMapJson: null,
                request.Culture,
                request.Samples)!;
            return Task.FromResult(Result.Success(new StructuredPreview(url, new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc))));
        }

        /// <summary>Lo que dice el canal de cada versión (E17): sin cambiarlo, ninguna tiene envíos ni retiro.</summary>
        public Func<IReadOnlyCollection<Guid>, IReadOnlyList<StructuredRetirementState>> NextRetirement { get; set; } = _ => [];

        public ConcurrentQueue<Guid[]> RetirementCalls { get; } = new();
        private readonly ConcurrentQueue<Guid> _retirementSignals = new();

        /// <summary>Cuántas veces se le pidió al canal que mire las versiones que ya no usa ese formulario.</summary>
        public int RetirementSignalsOf(Guid formId) => _retirementSignals.Count(id => id == formId);

        public Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
        {
            RetirementCalls.Enqueue([.. versionIds]);
            return Task.FromResult(NextRetirement(versionIds));
        }

        public Task ScheduleRetirementCheckAsync(Guid definitionId, CancellationToken ct)
        {
            _retirementSignals.Enqueue(definitionId);
            return Task.CompletedTask;
        }
    }
}
