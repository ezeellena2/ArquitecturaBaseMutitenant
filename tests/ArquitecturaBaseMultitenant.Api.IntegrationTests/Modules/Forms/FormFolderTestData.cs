using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Lo que arman las pruebas de carpetas (E26): por la API lo que hace una persona y en la base lo que no tiene ruta.</summary>
internal static class FormFolderTestData
{
    internal const string Folders = "/api/organization/forms/folders";
    private const string LibraryCategory = "Plantillas con carpeta";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static async Task<JsonElement> CreateDraftFormAsync(HttpClient client, string name)
    {
        using var created = await FormsTestData.PostIdempotentAsync(client, FormsTestData.Forms, new
        {
            name,
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new[] { new { type = "ShortText", label = "Nota", required = false } },
        });
        return await ReadAsync(created, HttpStatusCode.Created);
    }

    internal static async Task<JsonElement> CreateFolderAsync(HttpClient client, string name, Guid? parentFolderId = null, string? icon = null,
        params Guid[] formIds)
    {
        using var created = await FormsTestData.PostIdempotentAsync(client, Folders, new { name, parentFolderId, icon, formIds });
        return await ReadAsync(created, HttpStatusCode.Created);
    }

    internal static Guid IdOf(JsonElement body) => body.GetProperty("id").GetGuid();

    internal static uint VersionOf(JsonElement body) => body.GetProperty("version").GetUInt32();

    internal static Task<JsonElement> DetailAsync(HttpClient client, Guid folderId) =>
        client.GetFromJsonAsync<JsonElement>($"{Folders}/{folderId:D}", Ct);

    /// <summary>La versión con la que otra pantalla tendría abierta esa carpeta ahora.</summary>
    internal static async Task<uint> VersionAsync(HttpClient client, Guid folderId) => VersionOf(await DetailAsync(client, folderId));

    internal static Task<HttpResponseMessage> DeleteFolderAsync(HttpClient client, Guid folderId, uint version) =>
        client.DeleteAsync($"{Folders}/{folderId:D}?version={version}", Ct);

    internal static Task<HttpResponseMessage> MoveFolderAsync(HttpClient client, Guid folderId, Guid? parentFolderId, uint version) =>
        client.PutAsJsonAsync($"{Folders}/{folderId:D}/parent", new { parentFolderId, version }, Ct);

    /// <summary>Suma y saca formularios desde la carpeta.</summary>
    internal static Task<HttpResponseMessage> ChangeFormsAsync(HttpClient client, Guid folderId, uint version, Guid[] add, params Guid[] remove) =>
        client.PutAsJsonAsync($"{Folders}/{folderId:D}/forms", new { version, addFormIds = add, removeFormIds = remove }, Ct);

    internal static string FormPath(Guid formId) => $"{FormsTestData.Forms}/{formId:D}";

    internal static string CatalogPath(Guid catalogId) => $"{FormsTestData.Catalogs}/{catalogId:D}";

    /// <summary>Las carpetas de un formulario o de un catálogo (<see cref="FormPath"/> o <see cref="CatalogPath"/>).</summary>
    internal static Task<JsonElement> AssignedAsync(HttpClient client, string element) =>
        client.GetFromJsonAsync<JsonElement>($"{element}/folders", Ct);

    internal static string RevisionOf(JsonElement assigned) => assigned.GetProperty("revision").GetString()!;

    internal static Guid[] FolderIdsOf(JsonElement assigned) => [.. assigned.GetProperty("folderIds").EnumerateArray().Select(id => id.GetGuid())];

    /// <summary>Reemplaza todas las carpetas de un formulario o de un catálogo.</summary>
    internal static Task<HttpResponseMessage> AssignAsync(HttpClient client, string element, string revision, params Guid[] folderIds) =>
        client.PutAsJsonAsync($"{element}/folders", new { revision, folderIds }, Ct);

    /// <summary>El cuerpo de una respuesta que tiene que venir con ese status; si no, la prueba falla mostrando lo que llegó.</summary>
    internal static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"Se esperaba {(int)expected} y llegó {(int)response.StatusCode}: {text}");
        if (text.Length == 0) return default;
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    internal static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code) =>
        Assert.Equal(code, (await ReadAsync(response, expected)).GetProperty("code").GetString());

    /// <summary>
    /// Corre el primer pedido hasta que tiene todo escrito y sin confirmar, lanza el segundo, comprueba que lo esperó y devuelve las dos
    /// respuestas.
    /// </summary>
    internal static async Task<(HttpResponseMessage First, HttpResponseMessage Second)> RaceAsync(CommitHold hold, IServiceProvider services,
        Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        var (one, two) = await hold.RaceAsync(services, first, second, Ct);
        Assert.True(hold.SecondWaited, "El segundo pedido no esperó al primero.");
        return (await one, await two);
    }

    /// <summary>Si ese contexto está borrando algo de ese tipo: lo borrado sale del contexto al guardar, y su auditoría queda.</summary>
    internal static bool Deletes(DbContext context, string entityType) => context.ChangeTracker.Entries<AuditEntry>()
        .Any(entry => entry.Entity.Action == AuditAction.Deleted && entry.Entity.EntityType == entityType);

    internal static async Task<T> InTenantAsync<T>(ApiFactory factory, Guid tenantId, Func<ApplicationDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await read(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    /// <summary>Guarda esas entidades en la organización, en una sola transacción.</summary>
    internal static async Task SaveAsync(ApiFactory factory, Guid tenantId, params object[] entities)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await SaveAsync(scope.ServiceProvider, db => db.AddRangeAsync(entities, Ct));
    }

    /// <summary>Una carpeta con clave, que solo nace al usar una plantilla estándar.</summary>
    internal static async Task<(Guid Id, uint Version)> SeedSystemFolderAsync(ApiFactory factory, Guid tenantId, string name, string systemKey)
    {
        var folder = FormFolder.Create(null, name, "\U0001F3DB\uFE0F", systemKey).Value;
        await SaveAsync(factory, tenantId, folder);
        return (folder.Id, folder.Version);
    }

    internal static Task SeedManyFoldersAsync(ApiFactory factory, Guid tenantId, int count) =>
        SaveAsync(factory, tenantId, [.. Enumerable.Range(1, count).Select(number => FormFolder.Create(null, $"Carpeta {number:D3}").Value)]);

    /// <summary>Una plantilla común y una estándar, que guarda sus copias en la carpeta del sistema «ARCA».</summary>
    internal static async Task<(Guid NormalId, Guid SystemId)> SeedPublishedTemplatesAsync(ApiFactory factory, Guid actorId) =>
        (await PublishTemplateAsync(factory, actorId, "Plantilla normal", "PNM"),
            await PublishTemplateAsync(factory, actorId, "Plantilla ARCA", "PAR", "arca"));

    /// <summary>
    /// Una plantilla publicada, con la clave de su carpeta si es estándar. La biblioteca es de toda la plataforma: si otra prueba ya la
    /// publicó en esta base, es la misma. Van en la primera categoría, porque la propuesta de un documento mira solo las primeras veinte: la que
    /// otra prueba haya dejado ahí pasa al final.
    /// </summary>
    internal static async Task<Guid> PublishTemplateAsync(ApiFactory factory, Guid actorId, string name, string prefix, string? systemFolderKey = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var library = services.GetRequiredService<ApplicationDbContext>();
        var stored = await library.Set<FormTemplateCategory>().FirstOrDefaultAsync(row => row.Name == LibraryCategory, Ct);
        if (stored is not null && await library.Set<FormTemplate>().FirstOrDefaultAsync(row => row.CategoryId == stored.Id && row.Name == name, Ct)
            is { } published) return published.Id;

        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var last = await library.Set<FormTemplateCategory>().MaxAsync(row => (int?)row.Position, Ct) ?? 0;
        var category = stored ?? FormTemplateCategory.Create(LibraryCategory, last + 1).Value;
        var template = FormTemplate.Create(name, category.Id).Value;
        var draft = new FormTemplateDraft(name, null, prefix, "Enviar", FormAudience.Employees,
            [new FormTemplateQuestion(Guid.NewGuid(), FormQuestionType.ShortText, "Campo", false, MaxLength: 100)], [], [], [])
        {
            SystemFolderKey = systemFolderKey,
        };
        Assert.True(template.SaveDraft(draft.ToPackage(), category.Id, null, nowUtc).IsSuccess);
        var version = template.Publish(null, "Prueba de carpetas", actorId, nowUtc).Value.VersionToAdd!;
        await SaveAsync(services, async db =>
        {
            if (stored is null)
            {
                if (await db.Set<FormTemplateCategory>().OrderBy(row => row.Position).FirstOrDefaultAsync(Ct) is { } first) category.SwapPosition(first);
                db.Add(category);
            }

            db.AddRange(template, version);
            db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, actorId, "Preparar una plantilla de prueba", nowUtc));
        });
        return template.Id;
    }

    private static async Task SaveAsync(IServiceProvider services, Func<ApplicationDbContext, Task> write)
    {
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await write(services.GetRequiredService<ApplicationDbContext>());
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
