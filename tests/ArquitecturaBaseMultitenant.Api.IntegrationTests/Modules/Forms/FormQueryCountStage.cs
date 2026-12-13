using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Un formulario publicado (v1, para todos) con su estado y su versión activa, todavía sin guardar o ya guardado.</summary>
internal sealed record FormQueryForm(FormDefinition Definition, FormDefinitionState State, FormVersion Version)
{
    internal Guid Id => Definition.Id;

    internal Guid FieldId => FormDraft.QuestionsFromJson(Version.QuestionsJson)[0].FieldId;
}

/// <summary>
/// Una organización con su dueño y un host que graba el SQL (<see cref="RequestSqlRecorder"/>), con lo que hace falta para sembrar
/// filas «caras» y pedir páginas de 10 y de 100 con <see cref="ConstantQueryCount"/>.
/// </summary>
internal sealed class FormQueryCountStage : IAsyncDisposable
{
    /// <summary>Más que la página grande, así la de 100 vuelve llena.</summary>
    internal const int Volume = 110;

    internal static readonly DateTime StartUtc = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private FormQueryCountStage(ApiFactory factory) => Host = Recorder.Attach(factory);

    internal RequestSqlRecorder Recorder { get; } = new();

    internal WebApplicationFactory<Program> Host { get; }

    internal HttpClient Client { get; private set; } = null!;

    internal Guid TenantId { get; private set; }

    internal Guid OwnerId { get; private set; }

    internal static async Task<FormQueryCountStage> OpenAsync(ApiFactory factory, string name)
    {
        var stage = new FormQueryCountStage(factory);
        (stage.Client, stage.TenantId, stage.OwnerId) = await FormsTestData.BusinessAsync(factory, stage.Host, name);
        return stage;
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        await Host.DisposeAsync();
    }

    /// <summary>Una transacción con la organización en el alcance, en el host que atiende, así su caché se entera.</summary>
    internal async Task SaveAsync(Func<ApplicationDbContext, IServiceProvider, CancellationToken, Task> work, CancellationToken ct)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        // Como un pedido de la organización: retener un archivo lo exige.
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(TenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await work(db, services, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Cuentas con nombre, sin métodos de ingreso ni membresía.</summary>
    internal async Task<Guid[]> AccountsAsync(int count, string prefix, CancellationToken ct)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var users = services.GetRequiredService<IUserRepository>();
        var ids = new Guid[count];
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            for (var index = 0; index < count; index++)
                ids[index] = (await users.CreateAsync($"{prefix} {index:D3}", "es-AR", "America/Argentina/Buenos_Aires", token)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return ids;
    }

    /// <summary>Cuentas sumadas como miembros activos de la organización.</summary>
    internal async Task<(Guid MemberId, Guid UserId)[]> MembersAsync(int count, string prefix, CancellationToken ct)
    {
        var userIds = await AccountsAsync(count, prefix, ct);
        var members = new (Guid MemberId, Guid UserId)[count];
        await SaveAsync((db, _, _) =>
        {
            for (var index = 0; index < count; index++)
            {
                var member = Member.Invite(userIds[index]);
                Assert.True(member.Activate(StartUtc).IsSuccess);
                db.Add(member);
                members[index] = (member.Id, userIds[index]);
            }

            return Task.CompletedTask;
        }, ct);
        return members;
    }

    internal async Task<Guid> OwnerMemberIdAsync(CancellationToken ct)
    {
        var memberId = Guid.Empty;
        await SaveAsync(async (db, _, token) => memberId = await db.Set<Member>().Where(member => member.UserId == OwnerId)
            .Select(member => member.Id).SingleAsync(token), ct);
        return memberId;
    }

    /// <summary>Un catálogo a mano de texto con sus opciones activas.</summary>
    internal static (FormCatalog Catalog, FormCatalogItem[] Items) AddCatalog(ApplicationDbContext db, string name, int count)
    {
        var catalog = FormCatalog.CreateManual(name, null, FormCatalogValueType.Text);
        var items = new FormCatalogItem[count];
        for (var index = 0; index < count; index++)
            items[index] = FormCatalogItem.Create(catalog, index, $"C{index:D3}", $"Opción {index:D3}", null, null,
                isActive: true, position: index).Value;
        db.Add(catalog);
        db.AddRange(items);
        return (catalog, items);
    }

    internal static FormDraftQuestionInput TextQuestion() => new(null, FormQuestionType.ShortText, "Nombre", Help: null,
        Required: false, 80, null, null, null, CatalogId: null, Presentation: null, []);

    internal static FormDraftQuestionInput ChoiceQuestion(Guid catalogId) => new(null, FormQuestionType.Choice, "Opción", null, false,
        null, null, null, null, catalogId, null, []);

    /// <summary>Un formulario con una pregunta, publicado y activo, como lo deja «Publicar».</summary>
    internal static FormQueryForm Publish(ApplicationDbContext db, string name, string prefix, Guid ownerId,
        FormDraftQuestionInput question)
    {
        var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar", [question], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(StartUtc);
        var version = FormVersion.Seal(definition, 1, ownerId, StartUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
        db.AddRange(definition, state, version, publication);
        return new FormQueryForm(definition, state, version);
    }

    /// <summary>Una respuesta de un miembro, con el número que sigue.</summary>
    internal static FormRecord AddRecord(ApplicationDbContext db, FormQueryForm form, Guid userId, int minute)
    {
        var at = StartUtc.AddMinutes(minute);
        var record = FormRecord.CreateMember(form.Id, form.Version.Id, form.State.IssueNextNumber(),
            $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", userId, [], at, at);
        db.Add(record);
        return record;
    }

    /// <summary>Un documento leído del formulario por cada remitente, con su archivo retenido y su empresa, si se la pasa.</summary>
    internal async Task<Guid[]> AddDocumentsAsync(Guid[] senders, FormQueryForm form, Guid[]? companies, CancellationToken ct)
    {
        var fileIds = new Guid[senders.Length];
        await SaveAsync((_, services, _) =>
        {
            var files = services.GetRequiredService<StoredFileWriter>();
            for (var index = 0; index < senders.Length; index++)
                fileIds[index] = files.Add(new VerifiedFile("whatsapp:chat", Guid.NewGuid().ToString("N"), null, "archivo.pdf",
                    FileMediaTypes.Pdf, 640, new string('a', 64), null, null, TenantId)).Id;
            return Task.CompletedTask;
        }, ct);

        var documentIds = new Guid[senders.Length];
        await SaveAsync(async (_, services, token) =>
        {
            var files = services.GetRequiredService<StoredFileWriter>();
            var repository = services.GetRequiredService<IFormDocumentRepository>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            for (var index = 0; index < senders.Length; index++)
            {
                var received = now.AddMinutes(-index - 1);
                var document = FormDocument.Receive(fileIds[index], Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal,
                    senders[index], null, received, companyId: companies?[index]);
                Assert.True(document.BeginRead("[]", received));
                Assert.True(document.FinishClassified(new string('a', 64), "{}", [form.Id], null, received, "texto",
                    new string('1', 64)));
                Assert.NotNull(document.ChooseReadCandidate(form.Id, form.Version.Id, received));
                repository.Add(document);
                Assert.True(await files.TryRetainAsync(fileIds[index], FormDocument.FileUse, document.Id, token));
                documentIds[index] = document.Id;
            }
        }, ct);
        return documentIds;
    }

    /// <summary>Mide un <c>GET</c> paginado con <c>pageSize</c> 10 y 100: la página tiene que volver llena.</summary>
    internal Task AssertGetAsync(string route, string path, CancellationToken ct) =>
        ConstantQueryCount.AssertAsync(Recorder, route, size => ConstantQueryCount.GetPageAsync(Client, path, size, ct));

    /// <summary>Lo mismo para un <c>POST</c> de búsqueda, con el cuerpo que arma <paramref name="body"/> para cada tamaño.</summary>
    internal Task AssertPostAsync(string route, string path, Func<int, object> body, CancellationToken ct) =>
        ConstantQueryCount.AssertAsync(Recorder, route, async size =>
        {
            using var response = await Client.PostAsJsonAsync(path, body(size), ct);
            Assert.True(response.IsSuccessStatusCode,
                $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
            using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            Assert.Equal(size, result.RootElement.GetProperty("items").GetArrayLength());
        });
}
