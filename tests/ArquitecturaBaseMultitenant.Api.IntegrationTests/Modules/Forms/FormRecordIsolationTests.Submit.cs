using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Web_submit_returns_one_receipt_for_a_retried_multipart_and_rejects_a_changed_answer()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Envío web durable");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "WEB", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var fieldId = questions[0].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var key = Guid.CreateVersion7();
        using var first = await SendEntryAsync(respondent, formId, versionId, key, new[] { new { fieldId, value = "Está listo" } });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var receipt = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var recordId = receipt.GetProperty("recordId").GetGuid();
        Assert.EndsWith($"/{formId:D}/own-records/{recordId:D}", first.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal("WEB-000001", receipt.GetProperty("displayNumber").GetString());
        Assert.Empty(receipt.GetProperty("calculations").EnumerateArray());

        using var retried = await SendEntryAsync(respondent, formId, versionId, key, new[] { new { fieldId, value = "Está listo" } });
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.Equal(first.Headers.Location, retried.Headers.Location);
        Assert.True(retried.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(receipt.GetRawText(), (await retried.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());

        using var changed = await SendEntryAsync(respondent, formId, versionId, key, new[] { new { fieldId, value = "Otro valor" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
    }

    [Fact]
    public async Task Web_submit_rejects_busy_or_over_limit_body_before_reading_it()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Barrera de carga web");
        using var owner = client;
        var (formId, versionId, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "BAR",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = false }]);
        var route = $"{FormsTestData.Forms}/{formId:D}/records";
        using var scope = factory.Services.CreateScope();
        var slots = scope.ServiceProvider.GetRequiredService<IExclusiveSlots>();
        await using (var busy = await slots.TryTakeAsync(FormsEntryUploadSlotAttribute.Scope, ownerId, Ct))
        {
            Assert.NotNull(busy);
            using var rejected = await SendEntryAsync(owner, formId, versionId, Guid.NewGuid(), Array.Empty<object>());
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            Assert.NotNull(rejected.Headers.RetryAfter);
            Assert.Equal("Forms.Entry.UploadBusy", (await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        using var large = new MultipartFormDataContent();
        large.Headers.ContentLength = FormsEntryUploadSlotAttribute.MaxMultipartBytes + 1;
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = large };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var oversized = await owner.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        Assert.Equal(FormEntryErrors.TooLarge.Code, (await oversized.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Web_submit_releases_the_same_key_when_permission_is_lost_inside_the_write()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Permiso transitorio");
        using var owner = client;
        var (formId, versionId, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "PER",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = false }]);
        using var initial = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var gate = new EntryPermissionGate { DenyInsideTransaction = true };
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(gate);
            services.AddScoped<RolePermissionCache>();
            services.Replace(ServiceDescriptor.Scoped<IRolePermissionCache, EntryPermissionCache>());
        }));
        using var respondent = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        respondent.DefaultRequestHeaders.Authorization = initial.DefaultRequestHeaders.Authorization;
        var key = Guid.NewGuid();
        var answers = Array.Empty<object>();

        using var blocked = await SendEntryAsync(respondent, formId, versionId, key, answers);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.True(gate.ObservedTransaction);
        Assert.Equal(FormRecordErrors.NotAllowedCode, (await blocked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Set<FormRecord>().AnyAsync(record => record.DefinitionId == formId, Ct));
            Assert.False(await db.Set<DurableIdempotencyBinding>().AnyAsync(binding => binding.Key == key, Ct));
        }

        gate.DenyInsideTransaction = false;
        using var accepted = await SendEntryAsync(respondent, formId, versionId, key, answers);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Equal("PER-000001", (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("displayNumber").GetString());
    }

    [Fact]
    public async Task Web_submit_checks_items_photos_and_stale_versions_and_replays_the_sealed_calculations()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Carga web con fotos y cálculos");
        using var owner = client;
        var blockAlias = Guid.NewGuid();
        var quantityAlias = Guid.NewGuid();
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Pedido", "CWE", FormAudience.Employees,
            [
                new { type = "Rows", label = "Productos", required = false, clientFieldId = blockAlias, rows = new { minRows = 1, maxRows = 2 } },
                new { type = "Number", label = "Cantidad", required = false, clientFieldId = quantityAlias, rowsOf = blockAlias, decimals = 3 },
                new { type = "Calculation", label = "Importe", required = false, rowsOf = blockAlias,
                    calculation = new { decimals = 2, tokens = new[] { new { kind = "question", fieldId = quantityAlias } } } },
                new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 2 },
            ]);
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var ids = questions.Select(question => question.GetProperty("fieldId").GetGuid()).ToArray();
        var photo = ContractExamplePhoto.Create();
        var answers = new[] { new { fieldId = ids[0], rows = new object[][] { [], [new { fieldId = ids[1], value = "2.205" }] } } };

        using var stale = await SendEntryAsync(respondent, formId, Guid.NewGuid(), Guid.NewGuid(), answers, (ids[3], photo, "entrada.png"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(FormEntryErrors.VersionChanged.Code, (await stale.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        using var badPhoto = await SendEntryAsync(respondent, formId, versionId, Guid.NewGuid(), answers, (ids[3], "texto"u8.ToArray(), "entrada.png"));
        Assert.Equal(HttpStatusCode.BadRequest, badPhoto.StatusCode);
        var rejectedPhoto = await badPhoto.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormEntryErrors.AnswersInvalid.Code, rejectedPhoto.GetProperty("code").GetString());
        Assert.True(rejectedPhoto.GetProperty("errors").TryGetProperty($"questions.{ids[3]:D}", out _));

        var invalidRows = new[] { new { fieldId = ids[0], rows = new object[][] { [new { fieldId = ids[1], value = "sin número" }] } } };
        using var badRow = await SendEntryAsync(respondent, formId, versionId, Guid.NewGuid(), invalidRows, (ids[3], photo, "entrada.png"));
        Assert.Equal(HttpStatusCode.BadRequest, badRow.StatusCode);
        Assert.True((await badRow.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors")
            .TryGetProperty($"questions.{ids[0]:D}.0.{ids[1]:D}", out _));

        var key = Guid.NewGuid();
        using var sent = await SendEntryAsync(respondent, formId, versionId, key, answers, (ids[3], photo, "entrada.png"));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        var receipt = await sent.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("CWE-000001", receipt.GetProperty("displayNumber").GetString());
        Assert.Collection(receipt.GetProperty("calculations").EnumerateArray(), first =>
        {
            Assert.Equal(0, first.GetProperty("rowIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, first.GetProperty("value").ValueKind);
        }, second =>
        {
            Assert.Equal(1, second.GetProperty("rowIndex").GetInt32());
            Assert.Equal("2.2", second.GetProperty("value").GetProperty("number").GetString());
        });
        using var replay = await SendEntryAsync(respondent, formId, versionId, key, answers, (ids[3], photo, "entrada.png"));
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(receipt.GetRawText(), (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var link = await db.Set<FormRecordFile>().SingleAsync(file => file.RecordId == receipt.GetProperty("recordId").GetGuid(), Ct);
        var stored = await db.Set<StoredFile>().SingleAsync(file => file.Id == link.FileId, Ct);
        Assert.NotNull(stored.ThumbnailKey);
    }

    private static async Task<HttpResponseMessage> SendEntryAsync(HttpClient client, Guid formId, Guid versionId, Guid key, object answers,
        params (Guid FieldId, byte[] Bytes, string Name)[] files)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(versionId.ToString("D")), "versionId" },
            { new StringContent(JsonSerializer.Serialize(answers)), "answers" },
        };
        foreach (var file in files)
            form.Add(new ByteArrayContent(file.Bytes), $"file.{file.FieldId:D}", file.Name);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{formId:D}/records") { Content = form };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private sealed class EntryPermissionGate
    {
        public bool DenyInsideTransaction { get; set; }
        public bool ObservedTransaction { get; set; }
    }

    private sealed class EntryPermissionCache(RolePermissionCache inner, ApplicationDbContext db, EntryPermissionGate gate) : IRolePermissionCache
    {
        public async Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            var permissions = await inner.GetOrganizationPermissionsAsync(tenantId, userId, ct);
            if (!gate.DenyInsideTransaction || db.Database.CurrentTransaction is null) return permissions;
            gate.ObservedTransaction = true;
            return [.. permissions.Where(permission => permission != Permissions.Forms.RecordsCreate)];
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
            inner.GetCompanyPermissionsAsync(tenantId, userId, ct);
    }
}
