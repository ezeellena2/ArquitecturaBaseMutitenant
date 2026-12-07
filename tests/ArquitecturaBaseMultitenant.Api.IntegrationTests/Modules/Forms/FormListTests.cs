using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B10 (79, 264 y precisión 3): la lista «Formularios» suma, con <c>formrecords.read</c>, la cantidad de respuestas (de
/// <c>LastRecordNumber</c>) y la última (la de ese número), y quien ve respuestas sin <c>forms.read</c> lee <c>GET /overview</c>: solo
/// los publicados, con el nombre de su versión activa y nunca el del borrador. Los tres órdenes nuevos dejan a los formularios sin
/// respuestas al final en los dos sentidos, y una página se lee con las mismas consultas, tenga una fila o varias. E17 · B3: «Todos»
/// son los activos, los dados de baja tienen su filtro y su conteo, cada fila dice su baja y si tiene respuestas, y overview suma el
/// estado.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormListTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_list_brings_the_count_and_the_last_record_and_sorts_forms_without_records_last()
    {
        var world = await SeedAsync("Lista");

        var page = await ListAsync(world.Client, "");
        Assert.Equal(["Beta", "Delta", "Gamma", "Zeta borrador"], Names(page));
        var alfa = Item(page, world.Alfa);
        Assert.Equal(3, alfa.GetProperty("recordCount").GetInt32());
        var last = alfa.GetProperty("lastRecord");
        Assert.Equal(world.AlfaLast, last.GetProperty("id").GetGuid());
        Assert.Equal("ALF-000003", last.GetProperty("displayNumber").GetString());
        Assert.Equal(new DateTimeOffset(StartUtc.AddHours(2)), last.GetProperty("submittedAtUtc").GetDateTimeOffset());
        Assert.Equal("BET-000001", Item(page, world.Beta).GetProperty("lastRecord").GetProperty("displayNumber").GetString());
        Assert.Equal(0, Item(page, world.Gamma).GetProperty("recordCount").GetInt32());
        Assert.True(IsNull(Item(page, world.Gamma), "lastRecord"));
        Assert.Equal(0, Item(page, world.Delta).GetProperty("recordCount").GetInt32());

        // Sin respuestas, Delta y Gamma van al final en los dos sentidos, entre ellas por nombre.
        Assert.Equal(["Beta", "Zeta borrador", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=recordCount")));
        Assert.Equal(["Zeta borrador", "Beta", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=-recordCount")));
        Assert.Equal(["Beta", "Zeta borrador", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=lastRecordNumber")));
        Assert.Equal(["Zeta borrador", "Beta", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=-lastRecordNumber")));
        Assert.Equal(["Zeta borrador", "Beta", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=lastRecordAtUtc")));
        Assert.Equal(["Beta", "Zeta borrador", "Delta", "Gamma"], Names(await ListAsync(world.Client, "&sort=-lastRecordAtUtc")));
    }

    [Fact]
    public async Task Without_formrecords_read_the_list_hides_the_counts_and_does_not_sort_by_them()
    {
        var world = await SeedAsync("Sin respuestas");
        var designer = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);

        var page = await ListAsync(designer, "&sort=-recordCount");
        // El orden por respuestas vuelve al de siempre: así el orden tampoco deja ver los conteos.
        Assert.Equal(["Beta", "Delta", "Gamma", "Zeta borrador"], Names(page));
        Assert.All(page.GetProperty("items").EnumerateArray(), item =>
        {
            Assert.True(IsNull(item, "recordCount"));
            Assert.True(IsNull(item, "lastRecord"));
        });

        using var overview = await designer.GetAsync($"{FormsTestData.Forms}/overview", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, overview.StatusCode);
    }

    [Fact]
    public async Task Overview_lists_only_published_forms_with_their_active_name_even_after_a_draft_rename()
    {
        var world = await SeedAsync("Resumen");
        var viewer = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead);

        var page = await OverviewAsync(viewer, "");
        Assert.Equal(["Alfa", "Beta", "Gamma"], Names(page));
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        var alfa = Item(page, world.Alfa);
        Assert.Equal("ALF", alfa.GetProperty("prefix").GetString());
        Assert.Equal(3, alfa.GetProperty("recordCount").GetInt32());
        Assert.Equal("ALF-000003", alfa.GetProperty("lastRecord").GetProperty("displayNumber").GetString());
        Assert.DoesNotContain("Zeta borrador", page.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(0, Item(page, world.Gamma).GetProperty("recordCount").GetInt32());

        // La búsqueda mira el nombre que se ve: el del borrador no encuentra nada.
        Assert.Equal(["Alfa"], Names(await OverviewAsync(viewer, "&search=ALFA")));
        Assert.Empty(Names(await OverviewAsync(viewer, "&search=borrador")));
        Assert.Empty(Names(await OverviewAsync(viewer, "&search=Delta")));

        Assert.Equal(["Gamma", "Beta", "Alfa"], Names(await OverviewAsync(viewer, "&sort=-name")));
        Assert.Equal(["Beta", "Alfa", "Gamma"], Names(await OverviewAsync(viewer, "&sort=recordCount")));
        Assert.Equal(["Alfa", "Beta", "Gamma"], Names(await OverviewAsync(viewer, "&sort=-recordCount")));
        Assert.Equal(["Alfa", "Beta", "Gamma"], Names(await OverviewAsync(viewer, "&sort=lastRecordAtUtc")));
        Assert.Equal(["Beta", "Alfa", "Gamma"], Names(await OverviewAsync(viewer, "&sort=-lastRecordAtUtc")));
        Assert.Equal(["Alfa", "Beta", "Gamma"], Names(await OverviewAsync(viewer, "&sort=-lastRecordNumber")));

        using var unsorted = await viewer.GetAsync($"{FormsTestData.Forms}/overview?sort=questionCount", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unsorted.StatusCode);
        using var designList = await viewer.GetAsync(FormsTestData.Forms, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, designList.StatusCode);
    }

    [Fact]
    public async Task A_deactivated_form_leaves_the_active_ones_and_has_its_own_filter_count_and_overview_status()
    {
        var world = await SeedAsync("Dados de baja");
        using var deactivated = await world.Client.PostAsync($"{FormsTestData.Forms}/{world.Beta}/deactivation", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);

        var active = await ListAsync(world.Client, "");
        Assert.Equal(["Delta", "Gamma", "Zeta borrador"], Names(active));
        Assert.Equal(Names(active), Names(await ListAsync(world.Client, "&status=All")));
        Assert.True(Item(active, world.Alfa).GetProperty("hasRecords").GetBoolean());
        Assert.False(Item(active, world.Gamma).GetProperty("hasRecords").GetBoolean());
        Assert.False(Item(active, world.Delta).GetProperty("hasRecords").GetBoolean());
        Assert.All(active.GetProperty("items").EnumerateArray(), item => Assert.True(IsNull(item, "deactivatedAtUtc")));
        Assert.Equal(["Gamma", "Zeta borrador"], Names(await ListAsync(world.Client, "&status=Published")));
        Assert.Equal(["Delta"], Names(await ListAsync(world.Client, "&status=Drafts")));
        // Por estado, los publicados antes que los borradores, como siempre; los dados de baja no se mezclan con los activos.
        Assert.Equal("Delta", Names(await ListAsync(world.Client, "&sort=status"))[^1]);
        Assert.Equal("Delta", Names(await ListAsync(world.Client, "&sort=-status"))[0]);

        var gone = await ListAsync(world.Client, "&status=Deactivated&sort=status");
        Assert.Equal(["Beta"], Names(gone));
        var beta = Item(gone, world.Beta);
        Assert.Equal("Published", beta.GetProperty("status").GetString());
        Assert.False(IsNull(beta, "deactivatedAtUtc"));
        Assert.True(beta.GetProperty("hasRecords").GetBoolean());
        Assert.Equal(1, beta.GetProperty("recordCount").GetInt32());

        var counts = await GetPageAsync(world.Client, $"{FormsTestData.Forms}/filter-counts");
        Assert.Equal(3, counts.GetProperty("all").GetInt32());
        Assert.Equal(1, counts.GetProperty("deactivated").GetInt32());

        var viewer = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead);
        var published = await OverviewAsync(viewer, "");
        Assert.Equal(["Alfa", "Gamma"], Names(published));
        Assert.Equal(Names(published), Names(await OverviewAsync(viewer, "&status=Active")));
        Assert.True(IsNull(Item(published, world.Alfa), "deactivatedAtUtc"));
        var overviewGone = await OverviewAsync(viewer, "&status=Deactivated&sort=-recordCount");
        Assert.Equal(["Beta"], Names(overviewGone));
        Assert.False(IsNull(Item(overviewGone, world.Beta), "deactivatedAtUtc"));
        Assert.Empty(Names(await OverviewAsync(viewer, "&status=Deactivated&search=Gamma")));
    }

    [Fact]
    public async Task The_list_and_overview_read_a_page_with_the_same_queries_whatever_its_size()
    {
        var world = await SeedAsync("Consultas");
        var log = new CommandLog();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(new CommandRecorder(log)))));
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var reader = scope.ServiceProvider.GetRequiredService<IFormReader>();

        var (one, oneCommands) = await log.CountAsync(() => reader.ListAsync(new ListFormsRequest { Search = "Beta" }, Ct));
        var (all, allCommands) = await log.CountAsync(() => reader.ListAsync(new ListFormsRequest(), Ct));
        Assert.Single(one.Items);
        Assert.Equal(4, all.Items.Count);
        Assert.Equal(oneCommands, allCommands);
        // La cantidad y la última respuesta vienen en la página: ninguna otra consulta lee las respuestas.
        Assert.Single(log.Last, command => command.Contains("\"FormRecords\"", StringComparison.Ordinal)
            && command.Contains("LIMIT", StringComparison.Ordinal));

        var (single, singleCommands) = await log.CountAsync(() => reader.ListOverviewAsync(new ListFormOverviewRequest { Search = "Gamma" }, Ct));
        var (published, publishedCommands) = await log.CountAsync(() => reader.ListOverviewAsync(new ListFormOverviewRequest(), Ct));
        Assert.Single(single.Items);
        Assert.Equal(3, published.Items.Count);
        Assert.Equal(singleCommands, publishedCommands);
    }

    private static async Task<JsonElement> ListAsync(HttpClient client, string query) =>
        await GetPageAsync(client, $"{FormsTestData.Forms}?pageSize=50{query}");

    private static async Task<JsonElement> OverviewAsync(HttpClient client, string query) =>
        await GetPageAsync(client, $"{FormsTestData.Forms}/overview?pageSize=50{query}");

    private static async Task<JsonElement> GetPageAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {text}");
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static string[] Names(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!)];

    private static JsonElement Item(JsonElement page, Guid formId) =>
        page.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == formId);

    private static bool IsNull(JsonElement item, string property) =>
        !item.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null;

    // Alfa (ALF) se publicó con tres respuestas y después su borrador pasó a llamarse «Zeta borrador»; Beta (BET) tiene una sola, la
    // más nueva; Gamma está publicada sin respuestas, y Delta es solo un borrador.
    private async Task<World> SeedAsync(string name)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        World world = null!;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var (alfa, alfaLast) = AddForm(db, ownerId, "Alfa", "ALF", published: true, [0, 1, 2], renamedTo: "Zeta borrador");
            var (beta, _) = AddForm(db, ownerId, "Beta", "BET", published: true, [5]);
            var (gamma, _) = AddForm(db, ownerId, "Gamma", "GAM", published: true, []);
            var (delta, _) = AddForm(db, ownerId, "Delta", "DEL", published: false, []);
            world = new World(client, tenantId, alfa, alfaLast!.Value, beta, gamma, delta);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return world;
    }

    private static (Guid FormId, Guid? LastRecordId) AddForm(ApplicationDbContext db, Guid ownerId, string name, string prefix,
        bool published, int[] hours, string? renamedTo = null)
    {
        var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar",
            [new(null, FormQuestionType.ShortText, "Nombre", null, false, 80, null, null, null, null, null, [])], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        db.Add(definition);
        db.Add(state);
        if (!published) return (definition.Id, null);

        state.LockPrefix(StartUtc);
        var version = FormVersion.Seal(definition, 1, ownerId, StartUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
        db.Add(version);
        db.Add(publication);

        Guid? last = null;
        foreach (var hour in hours)
        {
            var submittedAtUtc = StartUtc.AddHours(hour);
            var record = FormRecord.CreateMember(definition.Id, version.Id, state.IssueNextNumber(),
                $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId, [], submittedAtUtc, submittedAtUtc);
            db.Add(record);
            last = record.Id;
        }

        if (renamedTo is not null)
        {
            var question = FormDraft.QuestionsFromJson(version.QuestionsJson)[0];
            Assert.True(definition.SaveDraft(renamedTo, prefix, FormAudience.Both, "Enviar",
                [new(question.FieldId, question.Type, question.Label, null, false, question.MaxLength, null, null, null, null, null, [])],
                [], isPrefixLocked: true, new HashSet<Guid> { question.FieldId }).IsSuccess);
        }

        return (definition.Id, last);
    }

    private sealed record World(HttpClient Client, Guid TenantId, Guid Alfa, Guid AlfaLast, Guid Beta, Guid Gamma, Guid Delta);

    // Cuenta solo los comandos de la llamada medida: la copia del host corre sus trabajos de fondo con la misma base.
    private sealed class CommandLog
    {
        private readonly AsyncLocal<bool> _measuring = new();
        private readonly ConcurrentQueue<string> _commands = new();

        public IReadOnlyList<string> Last { get; private set; } = [];

        public void Add(string command)
        {
            if (_measuring.Value) _commands.Enqueue(command);
        }

        public async Task<(T Result, int Commands)> CountAsync<T>(Func<Task<T>> read)
        {
            _commands.Clear();
            _measuring.Value = true;
            try
            {
                var result = await read();
                Last = [.. _commands];
                return (result, Last.Count);
            }
            finally
            {
                _measuring.Value = false;
            }
        }
    }

    private sealed class CommandRecorder(CommandLog log) : DbCommandInterceptor
    {
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            log.Add(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            log.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
