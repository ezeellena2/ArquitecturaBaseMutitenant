using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · B2: el único filtro de disponibilidad. <see cref="FormAvailabilityPolicy"/> en memoria y
/// <see cref="FormAvailabilityQueryFilters"/> en SQL dicen lo mismo, y el envío desde el chat no ofrece ni encuentra un formulario
/// dado de baja ni uno borrado; el de otra organización tampoco aparece. B3: dar de baja escribe solo la fila de estado, bajo su
/// bloqueo: guarda quién y cuándo, lo audita, frena con una publicación abierta, sin versión activa o ya dado de baja, y quien edita
/// el borrador guarda sin 409. B5: borrar es lógico, con la version del borrador, y solo sin respuestas, sin envíos abiertos (que
/// dice el canal, leído antes de la UoW) y sin una publicación en curso; conserva las versiones. B7: Forms le dice al canal qué
/// versiones ya no se usan, y una publicación abierta suspende la respuesta de su formulario.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormLifecycleTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_policy_and_the_sql_filter_agree_and_neither_a_deactivated_nor_a_deleted_form_is_offered_or_found()
    {
        var (_, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Disponibilidad");
        var (active, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Activo", "ACT", 0, StartUtc);
        var (deactivated, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Dado de baja", "BAJ", 0, StartUtc);
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BOR", 0, StartUtc);
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");
        await DeactivateAsync(tenantId, deactivated, ownerId);
        await DeleteAsync(tenantId, deleted);

        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Disponibilidad ajena");
        await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AJE", 0, StartUtc);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();

        // Las filas de estado de lo que la organización puede leer (lo borrado no llega) decididas en memoria, contra el filtro en SQL.
        var states = await (from form in db.Set<FormDefinition>().AsNoTracking()
                            join state in db.Set<FormDefinitionState>().AsNoTracking() on form.Id equals state.DefinitionId
                            select state).ToListAsync(Ct);
        Assert.Equal(new[] { active, deactivated, draft }.Order(), states.Select(state => state.DefinitionId).Order());
        var inMemory = states.Where(FormAvailabilityPolicy.IsAvailable).Select(state => state.DefinitionId).Order().ToArray();
        var inSql = (await FormAvailabilityQueryFilters.Available(db, tenantId).Select(row => row.Form.Id).ToListAsync(Ct))
            .Order().ToArray();
        Assert.Equal(inMemory, inSql);
        Assert.Equal([active], inSql);
        await AssertOnlyTheActiveIsSendableAsync(tenantId, active, [deactivated, deleted]);
    }

    [Fact]
    public async Task Deactivating_keeps_the_active_version_says_who_and_when_audits_it_and_a_second_time_is_already_deactivated()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dar de baja");
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 2, StartUtc);

        using var deactivated = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        var body = await ReadAsync(deactivated, HttpStatusCode.OK);
        var atUtc = body.GetProperty("deactivatedAtUtc").GetDateTimeOffset();

        using var detail = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
        var form = await ReadAsync(detail, HttpStatusCode.OK);
        var by = form.GetProperty("deactivated");
        Assert.False(string.IsNullOrWhiteSpace(by.GetProperty("byName").GetString()));
        Assert.Equal(atUtc, by.GetProperty("atUtc").GetDateTimeOffset());
        Assert.True(form.GetProperty("hasRecords").GetBoolean());
        Assert.Equal(1, form.GetProperty("activeVersion").GetProperty("number").GetInt32());

        // El alta la audita el interceptor; la baja, el servicio, porque la fila de estado no se audita sola.
        var entry = Assert.Single(await ReadInTenantAsync(tenantId, db => db.Set<AuditEntry>().AsNoTracking()
            .Where(row => row.EntityType == nameof(FormDefinition) && row.EntityId == formId && row.Action != AuditAction.Created)
            .ToListAsync(Ct)));
        Assert.Equal(AuditAction.Updated, entry.Action);
        Assert.Equal(ownerId, entry.ActorId);
        using (var changes = JsonDocument.Parse(entry.Changes))
        {
            Assert.Equal([FormLifecycleWriter.DeactivatedAuditKey], changes.RootElement.EnumerateObject().Select(field => field.Name));
        }

        using var again = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        Assert.Equal(FormDefinitionErrors.AlreadyDeactivatedCode, (await ReadAsync(again, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        var state = await StateAsync(tenantId, formId);
        Assert.Equal(atUtc.UtcDateTime, state.DeactivatedAtUtc);
        Assert.Equal(ownerId, state.DeactivatedByUserId);
        Assert.Equal(2, state.LastRecordNumber);
    }

    [Fact]
    public async Task An_open_publication_a_draft_or_a_deleted_form_is_not_deactivated()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Baja frenada");
        var (publishing, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Publicando", "PUB", 0, StartUtc);
        var openId = await OpenPublicationAsync(tenantId, publishing, ownerId);
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BOR", 0, StartUtc);
        await DeleteAsync(tenantId, deleted);

        using var open = await client.PostAsync($"{FormsTestData.Forms}/{publishing}/deactivation", content: null, Ct);
        var problem = await ReadAsync(open, HttpStatusCode.Conflict);
        Assert.Equal(FormPublicationErrors.InProgressCode, problem.GetProperty("code").GetString());
        Assert.Equal(openId, problem.GetProperty(FormPublicationErrors.PublicationIdKey).GetGuid());
        using var notPublished = await client.PostAsync($"{FormsTestData.Forms}/{draft}/deactivation", content: null, Ct);
        Assert.Equal(FormDefinitionErrors.NotPublishedCode, (await ReadAsync(notPublished, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        using var gone = await client.PostAsync($"{FormsTestData.Forms}/{deleted}/deactivation", content: null, Ct);
        Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(gone, HttpStatusCode.NotFound)).GetProperty("code").GetString());

        foreach (var formId in new[] { publishing, draft, deleted }) Assert.Null((await StateAsync(tenantId, formId)).DeactivatedAtUtc);
    }

    [Fact]
    public async Task Two_deactivations_at_once_wait_for_the_state_row_and_the_second_is_already_deactivated()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Baja doble");
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Doble", "DOB", 0, StartUtc);

        var (connection, transaction) = await FormsTestData.HoldFormStateAsync(factory, tenantId, formId);
        Task<HttpResponseMessage> first, second;
        await using (connection)
        await using (transaction)
        {
            first = client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
            second = client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
            await FormsTestData.WaitForFormStateWaiterAsync(factory);
            await transaction.RollbackAsync(Ct);
        }

        using var one = await first;
        using var other = await second;
        var outcomes = new[] { one, other }.Select(response => response.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], outcomes);
        var loser = one.StatusCode == HttpStatusCode.Conflict ? one : other;
        Assert.Equal(FormDefinitionErrors.AlreadyDeactivatedCode, (await ReadAsync(loser, HttpStatusCode.Conflict)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Whoever_edits_the_draft_saves_after_a_deactivation_without_a_409()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Baja y borrador");
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Editado", "EDI", 0, StartUtc);
        using var read = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
        var version = (await ReadAsync(read, HttpStatusCode.OK)).GetProperty("version").GetUInt32();

        using var deactivated = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        await ReadAsync(deactivated, HttpStatusCode.OK);

        using var saved = await client.PutAsJsonAsync($"{FormsTestData.Forms}/{formId}/draft", new
        {
            name = "Editado después de la baja",
            prefix = "EDI",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[] { new { fieldId, type = "ShortText", label = "Nombre completo", required = false, maxLength = 80 } },
            titles = Array.Empty<object>(),
            version,
        }, Ct);
        Assert.NotEqual(version, (await ReadAsync(saved, HttpStatusCode.OK)).GetProperty("version").GetUInt32());
        Assert.NotNull((await StateAsync(tenantId, formId)).DeactivatedAtUtc);
    }

    [Fact]
    public async Task Deleting_a_draft_and_a_published_form_without_responses_hides_them_and_keeps_their_versions()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrar");
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");
        var (published, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Publicado", "PUB", 0, StartUtc);
        var (kept, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Queda", "QUE", 0, StartUtc);

        foreach (var formId in new[] { draft, published })
        {
            using var deleted = await DeleteFormAsync(client, formId, await VersionOfAsync(client, formId));
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

            using var gone = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
            Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(gone, HttpStatusCode.NotFound)).GetProperty("code").GetString());
            using var again = await DeleteFormAsync(client, formId, 1);
            Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(again, HttpStatusCode.NotFound)).GetProperty("code").GetString());
        }

        using var list = await client.GetAsync(FormsTestData.Forms, Ct);
        Assert.Equal([kept], (await ReadAsync(list, HttpStatusCode.OK)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid()));

        // Es lógico: la fila queda marcada con quién y cuándo, y las versiones y la fila de estado se conservan.
        var rows = await ReadInTenantAsync(tenantId, db => db.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
            .Where(row => row.Id == draft || row.Id == published).ToListAsync(Ct));
        Assert.All(rows, row => Assert.True(row.IsDeleted && row.DeletedBy == ownerId && row.DeletedAtUtc is not null));
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, await ReadInTenantAsync(tenantId, db => db.Set<FormVersion>().CountAsync(row => row.DefinitionId == published, Ct)));
        Assert.NotNull(await StateAsync(tenantId, published));
    }

    [Fact]
    public async Task Deleting_is_refused_with_responses_an_open_publication_another_version_or_no_version()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrar frenado");
        var (answered, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Con respuestas", "RES", 1, StartUtc);
        var (publishing, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Publicando", "PUB", 0, StartUtc);
        var openId = await OpenPublicationAsync(tenantId, publishing, ownerId);
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");

        using (var withRecords = await DeleteFormAsync(client, answered, await VersionOfAsync(client, answered)))
        {
            Assert.Equal(FormDefinitionErrors.HasRecordsCode, (await ReadAsync(withRecords, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }

        using (var open = await DeleteFormAsync(client, publishing, await VersionOfAsync(client, publishing)))
        {
            var problem = await ReadAsync(open, HttpStatusCode.Conflict);
            Assert.Equal(FormPublicationErrors.InProgressCode, problem.GetProperty("code").GetString());
            Assert.Equal(openId, problem.GetProperty(FormPublicationErrors.PublicationIdKey).GetGuid());
        }

        using (var stale = await DeleteFormAsync(client, draft, await VersionOfAsync(client, draft) + 1))
        {
            Assert.Equal("General.ConcurrencyConflict", (await ReadAsync(stale, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }

        using (var noVersion = await client.DeleteAsync($"{FormsTestData.Forms}/{draft}", Ct))
        {
            Assert.True((await ReadAsync(noVersion, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("version", out _));
        }

        foreach (var formId in new[] { answered, publishing, draft })
        {
            using var still = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
            await ReadAsync(still, HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Open_sends_of_any_version_said_by_the_channel_before_the_transaction_refuse_the_deletion()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredFormChannel>();
            services.AddScoped<IStructuredFormChannel>(_ => channel);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Borrar con envíos");
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Con envíos", "ENV", 0, StartUtc);
        var activeId = await ActiveVersionIdAsync(tenantId, formId);
        await SealVersionAsync(tenantId, formId, ownerId, 2);
        var versionIds = await ReadInTenantAsync(tenantId, db => db.Set<FormVersion>().Where(row => row.DefinitionId == formId)
            .Select(row => row.Id).ToListAsync(Ct));
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");

        // El canal recibe todas las versiones, y un envío abierto de una sola alcanza para frenar.
        channel.NextRetirement = ids => [.. ids.Select(id => new StructuredRetirementState(id, id == activeId ? 1 : 0,
            id == activeId ? StartUtc.AddDays(1) : null, State: null, DeprecatedAtUtc: null))];
        using (var refused = await DeleteFormAsync(client, formId, await VersionOfAsync(client, formId)))
        {
            Assert.Equal(FormDefinitionErrors.HasOpenSendsCode, (await ReadAsync(refused, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }

        Assert.True(channel.RetirementCalls.TryDequeue(out var asked));
        Assert.Equal(versionIds.Order(), asked.Order());

        // Sin envíos abiertos se borra y agenda el retiro en el canal; un borrador, sin versiones, no le pregunta ni agenda retiro.
        channel.NextRetirement = ids => [.. ids.Select(id => new StructuredRetirementState(id, 0, null, null, null))];
        Assert.Equal(0, channel.RetirementSignalsOf(formId));
        using (var deleted = await DeleteFormAsync(client, formId, await VersionOfAsync(client, formId)))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.Equal(1, channel.RetirementSignalsOf(formId));

        using (var deletedDraft = await DeleteFormAsync(client, draft, await VersionOfAsync(client, draft)))
        {
            Assert.Equal(HttpStatusCode.NoContent, deletedDraft.StatusCode);
        }

        Assert.Single(channel.RetirementCalls);
        Assert.Equal(0, channel.RetirementSignalsOf(draft));
    }

    [Fact]
    public async Task The_replaced_the_failed_and_every_version_of_a_deactivated_or_deleted_form_are_retired_and_an_open_publication_suspends_its_form()
    {
        var (_, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Versiones retiradas");
        // La 1, reemplazada por la 2, que es la activa; la 3, de una publicación que no salió.
        var (replaced, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Reemplazado", "REE", 0, StartUtc);
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, replaced, ownerId, 0, StartUtc, (_, _) => []);
        await FailedVersionAsync(tenantId, replaced, ownerId, 3);
        var (deactivated, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "De baja", "DBJ", 0, StartUtc);
        await DeactivateAsync(tenantId, deactivated, ownerId);
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BRD", 0, StartUtc);
        await DeleteAsync(tenantId, deleted);
        // Publicando la 3 de uno con la 1 reemplazada: nada de ese formulario se retira hasta que termine.
        var (publishing, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Publicando", "PUB", 0, StartUtc);
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, publishing, ownerId, 0, StartUtc, (_, _) => []);
        await OpenPublicationAsync(tenantId, publishing, ownerId, number: 3);

        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Versiones ajenas");
        var (foreign, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AJN", 0, StartUtc);
        await DeactivateAsync(otherTenantId, foreign, otherOwnerId);

        var versions = await VersionsByNumberAsync(tenantId, [replaced, deactivated, deleted, publishing]);
        Assert.Equal(8, versions.Count);
        var foreignVersion = Assert.Single(await VersionsByNumberAsync(otherTenantId, [foreign])).Value;

        // Como lo pregunta el canal, por organización y fuera de toda transacción; un id ajeno o inexistente no está retirado.
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var retired = await services.GetRequiredService<IStructuredFormSource>()
            .FilterRetiredAsync([.. versions.Values, foreignVersion, Guid.NewGuid()], Ct);

        Guid[] expected = [versions[(replaced, 1)], versions[(replaced, 3)], versions[(deactivated, 1)], versions[(deleted, 1)]];
        Assert.Equal(expected.Order(), retired.Order());
    }

    [Fact]
    public async Task The_retired_versions_of_one_form_are_listed_by_pages_with_the_same_rule_even_if_it_was_deleted()
    {
        var (_, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Versiones de un formulario");
        var (replaced, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Reemplazado", "RVF", 0, StartUtc);
        for (var number = 3; number <= 6; number++) await FailedVersionAsync(tenantId, replaced, ownerId, number);
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BVF", 0, StartUtc);
        await SealVersionAsync(tenantId, deleted, ownerId, 2);
        await DeleteAsync(tenantId, deleted);
        var (publishing, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Publicando", "PVF", 0, StartUtc);
        await OpenPublicationAsync(tenantId, publishing, ownerId);
        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Versiones de otra");
        var (foreign, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AVF", 0, StartUtc);
        await DeactivateAsync(otherTenantId, foreign, otherOwnerId);
        var active = await ActiveVersionIdAsync(tenantId, replaced);
        var versions = await VersionsByNumberAsync(tenantId, [replaced, deleted]);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var source = services.GetRequiredService<IStructuredFormSource>();

        // De a dos: la página avanza por todas las versiones, así la activa no la corta ni aparece.
        Assert.Equal(versions.Where(version => version.Key.FormId == replaced && version.Value != active).Select(version => version.Value).Order(),
            (await ListAsync(replaced, limit: 2)).Order());
        Assert.Equal(versions.Where(version => version.Key.FormId == deleted).Select(version => version.Value).Order(),
            (await ListAsync(deleted, limit: 200)).Order());
        // Con una publicación abierta nada se retira; uno ajeno o inexistente no tiene versiones acá.
        Assert.Empty(await ListAsync(publishing, limit: 200));
        Assert.Empty(await ListAsync(foreign, limit: 200));
        Assert.Empty(await ListAsync(Guid.CreateVersion7(), limit: 200));

        async Task<IReadOnlyList<Guid>> ListAsync(Guid formId, int limit)
        {
            var listed = new List<Guid>();
            Guid? after = null;
            for (var pages = 0; pages < 10; pages++)
            {
                var page = await source.ListRetiredVersionsAsync(formId, after, limit, Ct);
                Assert.True(page.VersionIds.Count <= limit);
                listed.AddRange(page.VersionIds);
                if (page.Next is null) return listed;
                after = page.Next;
            }

            throw new InvalidOperationException("The pages never end.");
        }
    }

    private static Task<HttpResponseMessage> DeleteFormAsync(HttpClient client, Guid formId, uint version) =>
        client.DeleteAsync($"{FormsTestData.Forms}/{formId}?version={version}", Ct);

    private static async Task<uint> VersionOfAsync(HttpClient client, Guid formId)
    {
        using var detail = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
        return (await ReadAsync(detail, HttpStatusCode.OK)).GetProperty("version").GetUInt32();
    }

    // Una versión sellada sin publicación abierta, como la deja una publicación que no salió.
    private async Task SealVersionAsync(Guid tenantId, Guid formId, Guid ownerId, int number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db =>
        {
            var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
            db.Add(FormVersion.Seal(definition, number, ownerId, StartUtc).Value);
        });
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private Task<FormDefinitionState> StateAsync(Guid tenantId, Guid formId) =>
        ReadInTenantAsync(tenantId, db => db.Set<FormDefinitionState>().AsNoTracking().SingleAsync(row => row.DefinitionId == formId, Ct));

    private async Task<T> ReadInTenantAsync<T>(Guid tenantId, Func<ApplicationDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await read(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    // Una versión sellada cuya publicación no salió (Failed), como la deja un rechazo del canal o «Descartar esta publicación».
    private async Task FailedVersionAsync(Guid tenantId, Guid formId, Guid ownerId, int number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db =>
        {
            var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
            var version = FormVersion.Seal(definition, number, ownerId, StartUtc).Value;
            var publication = FormPublication.Create(formId, version.Id, ownerId, StartUtc);
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.Fail("Meta.Rejected", issuesJson: null, StartUtc).IsSuccess);
            db.AddRange(version, publication);
        });
    }

    // Las versiones selladas de esos formularios por su número, también las de uno borrado.
    private Task<Dictionary<(Guid FormId, int Number), Guid>> VersionsByNumberAsync(Guid tenantId, Guid[] formIds) =>
        ReadInTenantAsync(tenantId, db => db.Set<FormVersion>().AsNoTracking()
            .Where(row => formIds.Contains(row.DefinitionId))
            .ToDictionaryAsync(row => (row.DefinitionId, row.Number), row => row.Id, Ct));

    // Una publicación pedida y sin terminar (Pending) de la versión 2, o de la que se pida, como la deja «Publicar» hasta que el canal
    // contesta.
    private async Task<Guid> OpenPublicationAsync(Guid tenantId, Guid formId, Guid ownerId, int number = 2)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var publicationId = Guid.Empty;
        await SaveAsync(services, async db =>
        {
            var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
            var version = FormVersion.Seal(definition, number, ownerId, StartUtc).Value;
            var publication = FormPublication.Create(formId, version.Id, ownerId, StartUtc);
            db.AddRange(version, publication);
            publicationId = publication.Id;
        });
        return publicationId;
    }

    // El envío desde el chat, con la organización como la deja el canal: la lista y la búsqueda por id solo ven el activo.
    private async Task AssertOnlyTheActiveIsSendableAsync(Guid tenantId, Guid active, Guid[] hiddenForms)
    {
        var hiddenVersions = new Dictionary<Guid, Guid>();
        foreach (var hidden in hiddenForms) hiddenVersions[hidden] = await ActiveVersionIdAsync(tenantId, hidden);

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var source = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
        var recipient = StructuredRecipient.Contact(Guid.NewGuid());
        var offered = await source.ListSendableAsync(recipient, new ListFormsRequest(), Ct);
        Assert.Equal([active], offered.Items.Select(choice => choice.DefinitionId));
        Assert.Equal(1, offered.TotalCount);
        Assert.Equal([active], (await source.ListSendableAsync(recipient, new ListFormsRequest { Search = "ACTIVO" }, Ct)).Items
            .Select(choice => choice.DefinitionId));
        Assert.Empty((await source.ListSendableAsync(recipient, new ListFormsRequest { Search = "baja" }, Ct)).Items);

        var activeVersion = Assert.Single(offered.Items).VersionId;
        Assert.NotNull(await source.FindSendableAsync(recipient, active, activeVersion, Ct));
        foreach (var (hidden, versionId) in hiddenVersions)
        {
            Assert.Null(await source.FindSendableAsync(recipient, hidden, versionId, Ct));
        }
    }

    private async Task<Guid> SeedDraftAsync(Guid tenantId, string name, string prefix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Nombre", Help: null, Required: false, 80, null, null, null,
                CatalogId: null, Presentation: null, [])], []).Value;
        await SaveAsync(services, db =>
        {
            db.AddRange(definition, FormDefinitionState.Create(definition.Id));
            return Task.CompletedTask;
        });
        return definition.Id;
    }

    private async Task DeactivateAsync(Guid tenantId, Guid formId, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db =>
        {
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == formId, Ct);
            Assert.True(state.Deactivate(userId, StartUtc.AddHours(1)).IsSuccess);
        });
    }

    // Borrar es lógico: el interceptor convierte el Remove en IsDeleted, y el filtro SoftDelete lo saca de las lecturas.
    private async Task DeleteAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(services, async db => db.Remove(await db.Set<FormDefinition>().SingleAsync(row => row.Id == formId, Ct)));
    }

    private async Task<Guid> ActiveVersionIdAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return (await services.GetRequiredService<ApplicationDbContext>().Set<FormDefinitionState>().AsNoTracking()
            .SingleAsync(row => row.DefinitionId == formId, Ct)).ActiveVersionId!.Value;
    }

    private static async Task SaveAsync(IServiceProvider services, Func<ApplicationDbContext, Task> work)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await work(db);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
