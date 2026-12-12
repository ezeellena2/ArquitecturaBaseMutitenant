using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>E20, «Reintentos» y «Solo la versión activa»: la comprobación con el lock, la relectura y los rechazos sin rastro.</summary>
public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Web_submit_rechecks_deactivation_and_a_new_version_under_the_lock_without_leaving_a_record_or_a_binding()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Cambio entre la comprobación y el lock");
        using var owner = client;
        var (deactivatedForm, deactivatedVersion, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "BAJ",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = false }]);
        var (replacedForm, replacedVersion, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Pedido", "NUE",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = false }]);
        using var initial = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var gate = new EntryWriteGate();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(gate);
            services.AddScoped<RolePermissionCache>();
            services.Replace(ServiceDescriptor.Scoped<IRolePermissionCache, EntryWriteGateCache>());
        }));
        using var respondent = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        respondent.DefaultRequestHeaders.Authorization = initial.DefaultRequestHeaders.Authorization;

        gate.Arm(async () =>
        {
            using var deactivated = await owner.PostAsync($"{FormsTestData.Forms}/{deactivatedForm:D}/deactivation", content: null, Ct);
            deactivated.EnsureSuccessStatusCode();
        });
        var deactivatedKey = Guid.NewGuid();
        using var closed = await SendEntryAsync(respondent, deactivatedForm, deactivatedVersion, deactivatedKey, Array.Empty<object>());
        Assert.True(gate.Fired);
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Equal(FormEntryErrors.Deactivated.Code, (await closed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        gate.Arm(() => ActivateNextVersionAsync(tenantId, replacedForm, ownerId));
        var replacedKey = Guid.NewGuid();
        using var stale = await SendEntryAsync(respondent, replacedForm, replacedVersion, replacedKey, Array.Empty<object>());
        Assert.True(gate.Fired);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(FormEntryErrors.VersionChanged.Code, (await stale.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<FormRecord>().AnyAsync(record => record.DefinitionId == deactivatedForm || record.DefinitionId == replacedForm, Ct));
        Assert.False(await db.Set<DurableIdempotencyBinding>().AnyAsync(binding => binding.Key == deactivatedKey || binding.Key == replacedKey, Ct));
        var numbers = await db.Set<FormDefinitionState>().AsNoTracking()
            .Where(state => state.DefinitionId == deactivatedForm || state.DefinitionId == replacedForm)
            .Select(state => state.LastRecordNumber).ToArrayAsync(Ct);
        Assert.All(numbers, number => Assert.Equal(0, number));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Web_submit_replays_the_first_receipt_after_the_form_is_deactivated_or_republished(bool deactivate)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, deactivate ? "Reintento tras la baja" : "Reintento tras otra versión");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "REI",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var answers = new[] { new { fieldId = questions[0].GetProperty("fieldId").GetGuid(), value = "Listo" } };
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var key = Guid.NewGuid();
        using var first = await SendEntryAsync(respondent, formId, versionId, key, answers);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var receipt = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);

        if (deactivate)
        {
            using var deactivated = await owner.PostAsync($"{FormsTestData.Forms}/{formId:D}/deactivation", content: null, Ct);
            deactivated.EnsureSuccessStatusCode();
        }
        else
        {
            await ActivateNextVersionAsync(tenantId, formId, ownerId);
        }

        using var retried = await SendEntryAsync(respondent, formId, versionId, key, answers);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.True(retried.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(first.Headers.Location, retried.Headers.Location);
        var replayed = await retried.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(receipt.GetProperty("recordId").GetGuid(), replayed.GetProperty("recordId").GetGuid());
        Assert.Equal("REI-000001", replayed.GetProperty("displayNumber").GetString());

        using var fresh = await SendEntryAsync(respondent, formId, versionId, Guid.NewGuid(), answers);
        Assert.Equal(HttpStatusCode.Conflict, fresh.StatusCode);
        Assert.Equal(deactivate ? FormEntryErrors.Deactivated.Code : FormEntryErrors.VersionChanged.Code,
            (await fresh.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Web_submit_rejects_the_same_key_with_the_same_file_name_and_other_content()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Misma clave, otra foto");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "FOT",
            FormAudience.Employees, [new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 1 }]);
        var photoField = questions[0].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var key = Guid.NewGuid();

        using var first = await SendEntryAsync(respondent, formId, versionId, key, Array.Empty<object>(), (photoField, Photo(SKColors.Coral), "entrada.png"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var changed = await SendEntryAsync(respondent, formId, versionId, key, Array.Empty<object>(), (photoField, Photo(SKColors.Teal), "entrada.png"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        Assert.Equal(ApiErrorCodes.IdempotencyKeyReused, (await changed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Set<FormRecord>().CountAsync(record => record.DefinitionId == formId, Ct));
    }

    [Fact]
    public async Task Web_submit_rejected_after_issuing_the_number_keeps_no_files_and_does_not_consume_the_number()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Rechazo después del número");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "NUM",
            FormAudience.Employees,
            [
                new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 1 },
                new { type = "Photo", label = "Salida", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 1 },
            ]);
        var entrance = questions[0].GetProperty("fieldId").GetGuid();
        var exit = questions[1].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var photo = ContractExamplePhoto.Create();

        // La foto que falta la revisa el vínculo de archivos, que corre dentro de la UoW después de emitir el número.
        using var missing = await SendEntryAsync(respondent, formId, versionId, Guid.NewGuid(), Array.Empty<object>(), (entrance, photo, "entrada.png"));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var rejected = await missing.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormEntryErrors.AnswersInvalid.Code, rejected.GetProperty("code").GetString());
        Assert.True(rejected.GetProperty("errors").TryGetProperty($"questions.{exit:D}", out _));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Set<FormRecord>().AnyAsync(record => record.DefinitionId == formId, Ct));
            Assert.False(await db.Set<StoredFile>().AnyAsync(Ct));
            Assert.Equal(0, await db.Set<FormDefinitionState>().Where(state => state.DefinitionId == formId)
                .Select(state => state.LastRecordNumber).SingleAsync(Ct));
        }

        using var sent = await SendEntryAsync(respondent, formId, versionId, Guid.NewGuid(), Array.Empty<object>(),
            (entrance, photo, "entrada.png"), (exit, photo, "salida.png"));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal("NUM-000001", (await sent.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("displayNumber").GetString());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.Set<StoredFile>().CountAsync(Ct));
        }
    }

    [Fact]
    public async Task Web_submit_with_the_same_key_in_parallel_stores_one_record()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Misma clave en paralelo");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "PAR",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var answers = new[] { new { fieldId = questions[0].GetProperty("fieldId").GetGuid(), value = "Listo" } };
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var key = Guid.NewGuid();

        var responses = await Task.WhenAll(
            SendEntryAsync(respondent, formId, versionId, key, answers),
            SendEntryAsync(respondent, formId, versionId, key, answers));
        try
        {
            var created = responses.Where(response => response.StatusCode == HttpStatusCode.Created && !response.Headers.Contains("Idempotent-Replayed"));
            Assert.Single(created);
            var other = responses.Single(response => !created.Contains(response));
            if (other.StatusCode == HttpStatusCode.Created)
            {
                Assert.True(other.Headers.Contains("Idempotent-Replayed"));
            }
            else
            {
                var code = (await other.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
                Assert.Contains((other.StatusCode, code), new (HttpStatusCode, string?)[]
                {
                    (HttpStatusCode.TooManyRequests, "Forms.Entry.UploadBusy"),
                    (HttpStatusCode.Conflict, ApiErrorCodes.InProgress),
                });
            }
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Set<FormRecord>().CountAsync(record => record.DefinitionId == formId, Ct));
    }

    [Fact]
    public async Task Web_submit_with_a_key_already_used_by_another_member_gets_its_own_record()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Misma clave, otro miembro");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "OTR",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var answers = new[] { new { fieldId = questions[0].GetProperty("fieldId").GetGuid(), value = "Listo" } };
        using var first = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        using var second = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var key = Guid.NewGuid();

        using var mine = await SendEntryAsync(first, formId, versionId, key, answers);
        using var theirs = await SendEntryAsync(second, formId, versionId, key, answers);
        Assert.Equal(HttpStatusCode.Created, mine.StatusCode);
        Assert.Equal(HttpStatusCode.Created, theirs.StatusCode);
        Assert.False(theirs.Headers.Contains("Idempotent-Replayed"));
        var mineReceipt = await mine.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var theirReceipt = await theirs.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.NotEqual(mineReceipt.GetProperty("recordId").GetGuid(), theirReceipt.GetProperty("recordId").GetGuid());
        Assert.Equal("OTR-000001", mineReceipt.GetProperty("displayNumber").GetString());
        Assert.Equal("OTR-000002", theirReceipt.GetProperty("displayNumber").GetString());

        using var mineAgain = await SendEntryAsync(first, formId, versionId, key, answers);
        Assert.True(mineAgain.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(mineReceipt.GetRawText(), (await mineAgain.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());
        using var theirsAgain = await SendEntryAsync(second, formId, versionId, key, answers);
        Assert.True(theirsAgain.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(theirReceipt.GetRawText(), (await theirsAgain.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());
    }

    private async Task ActivateNextVersionAsync(Guid tenantId, Guid formId, Guid ownerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = new DateTime(2026, 12, 4, 17, 0, 0, DateTimeKind.Utc);
            var definition = await db.Set<FormDefinition>().SingleAsync(d => d.Id == formId, ct);
            var state = await db.Set<FormDefinitionState>().SingleAsync(s => s.DefinitionId == formId, ct);
            var number = await db.Set<FormVersion>().Where(v => v.DefinitionId == formId).MaxAsync(v => v.Number, ct) + 1;
            var version = FormVersion.Seal(definition, number, ownerId, nowUtc).Value;
            var publication = FormPublication.Create(formId, version.Id, ownerId, nowUtc);
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
            db.Add(version);
            db.Add(publication);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static byte[] Photo(SKColor color)
    {
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(color);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>Corre una vez una acción ajena dentro de la escritura, después de la comprobación previa y antes del lock del formulario.</summary>
    private sealed class EntryWriteGate
    {
        private Func<Task>? pending;
        public bool Fired { get; private set; }

        public void Arm(Func<Task> action)
        {
            pending = action;
            Fired = false;
        }

        public async Task RunOnceAsync()
        {
            if (Interlocked.Exchange(ref pending, null) is not { } action) return;
            Fired = true;
            await action();
        }
    }

    private sealed class EntryWriteGateCache(RolePermissionCache inner, ApplicationDbContext db, EntryWriteGate gate) : IRolePermissionCache
    {
        public async Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            if (db.Database.CurrentTransaction is not null) await gate.RunOnceAsync();
            return await inner.GetOrganizationPermissionsAsync(tenantId, userId, ct);
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
            inner.GetCompanyPermissionsAsync(tenantId, userId, ct);
    }
}
