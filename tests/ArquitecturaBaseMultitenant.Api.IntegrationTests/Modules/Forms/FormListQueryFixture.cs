using System.Data.Common;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Arma volumen en dos organizaciones y captura el SQL de las rutas de listado, con sus parámetros.</summary>
internal sealed class FormListQueryFixture : IAsyncDisposable
{
    private static readonly DateTime StartUtc = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int LocalRows = 120;
    private const int OtherRows = 2_400;
    private readonly WebApplicationFactory<Program> host;
    private readonly SqlCapture capture = new();
    private HttpClient? client;

    internal FormListQueryFixture(ApiFactory factory)
    {
        host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
    }

    internal IReadOnlyList<ListQuery> Lists { get; private set; } = [];
    internal Guid TenantId { get; private set; }

    internal async Task SeedAsync(ApiFactory factory, CancellationToken ct)
    {
        var current = await FormsTestData.BusinessAsync(factory, host, "Listados");
        client = current.Client;
        TenantId = current.TenantId;
        var other = await FormsTestData.BusinessAsync(factory, "Otra organización");
        using var otherClient = other.Client;
        await SeedDefinitionsAndCatalogsAsync(factory, current.TenantId, LocalRows, current.OwnerId, ct);
        await SeedDefinitionsAndCatalogsAsync(factory, other.TenantId, OtherRows, null, ct);
        var form = await FormsTestData.SeedPublishedFormAsync(factory, current.TenantId, current.OwnerId, "Respuestas", "VIS",
            LocalRows, StartUtc, "Ejemplo");
        await FormsTestData.SeedPublishedFormAsync(factory, other.TenantId, other.OwnerId, "Respuestas ajenas", "VIS",
            OtherRows, StartUtc, "Otro");

        Lists =
        [
            new(HttpMethod.Get, FormsTestData.Catalogs, "FormCatalogs", LocalRows),
            new(HttpMethod.Get, FormsTestData.Forms, "FormDefinitions", LocalRows + 1),
            new(HttpMethod.Post, $"{FormsTestData.Forms}/{form.FormId}/records/search", "FormRecords", LocalRows),
        ];
    }

    internal async Task AssertPageAsync(ListQuery query, int pageSize, CancellationToken ct)
    {
        using var request = query.Method == HttpMethod.Post
            ? new HttpRequestMessage(query.Method, query.Path) { Content = JsonContent.Create(new { pageSize }) }
            : new HttpRequestMessage(query.Method, $"{query.Path}?pageSize={pageSize}");
        using var response = await client!.SendAsync(request, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        Assert.Equal(query.TotalCount, result.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(pageSize, result.RootElement.GetProperty("items").GetArrayLength());
    }

    internal Read[] TakeReads() => capture.Take();

    internal async Task<(Guid Small, Guid Large)> SeedEntryFormsAsync(ApiFactory factory, CancellationToken ct)
    {
        var current = await FormsTestData.BusinessAsync(factory, host, "Carga de opciones");
        client = current.Client;
        var catalogs = new List<Guid>();
        for (var index = 1; index <= 12; index++)
        {
            var source = await FormsTestData.CreateManualAsync(factory, current.TenantId, $"Zona {index}", ("N", "Norte"));
            FormCatalogFieldInput zone = new(null, "zona", "zona", "Zona", FormCatalogFieldType.Catalog, source.Id,
                false, false, null, null, null);
            var catalog = await FormsTestData.CreateManualAsync(factory, current.TenantId, $"Proveedor {index}", [zone], [("P", "Proveedor")]);
            await SetEntryPresentationAsync(factory, current.TenantId, catalog.Id, source.Id, ct);
            catalogs.Add(catalog.Id);
        }

        var small = await SeedEntryFormAsync(factory, current.TenantId, current.OwnerId, "Una pregunta", "UNQ", catalogs.Take(1), ct);
        var large = await SeedEntryFormAsync(factory, current.TenantId, current.OwnerId, "Varias preguntas", "VAQ", catalogs, ct);
        return (small, large);
    }

    private static async Task SetEntryPresentationAsync(ApiFactory factory, Guid tenantId, Guid catalogId, Guid sourceId, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var catalog = await db.Set<FormCatalog>().SingleAsync(row => row.Id == catalogId, token);
            var item = await db.Set<FormCatalogItem>().SingleAsync(row => row.CatalogId == catalogId, token);
            var source = await db.Set<FormCatalogItem>().Where(row => row.CatalogId == sourceId).Select(row => row.Id).SingleAsync(token);
            var field = Assert.Single(FormCatalogField.ListFromJson(catalog.FieldsJson));
            Assert.True(item.SetFieldValues(catalog, 0, new Dictionary<Guid, JsonElement?> { [field.Id] = JsonSerializer.SerializeToElement(source) }).IsSuccess);
            return catalog.ChangePresentation(new FormCatalogPresentation([FormCatalogPresentation.Field(field.Id)], []));
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    internal async Task AssertEntryAsync(Guid formId, int count, CancellationToken ct)
    {
        using var response = await client!.GetAsync($"{FormsTestData.Forms}/{formId:D}/entry", ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var questions = result.RootElement.GetProperty("questions");
        Assert.Equal(count, questions.GetArrayLength());
        Assert.All(questions.EnumerateArray(), question =>
        {
            var options = question.GetProperty("options");
            Assert.Equal(1, options.GetProperty("total").GetInt32());
            Assert.Equal("Norte", options.GetProperty("single").GetProperty("text").GetString());
        });
    }

    private async Task<Guid> SeedEntryFormAsync(ApiFactory factory, Guid tenantId, Guid ownerId, string name, string prefix,
        IEnumerable<Guid> catalogs, CancellationToken ct)
    {
        var questions = catalogs.Select((catalogId, index) => new { type = "Choice", label = $"Proveedor {index + 1}", catalogId, required = false });
        using var request = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new { name, prefix, audience = "Employees", submitLabel = "Enviar", questions }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client!.SendAsync(request, ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var formId = result.RootElement.GetProperty("id").GetGuid();
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, formId, ownerId, 0, StartUtc, (_, _) => []);
        return formId;
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        await host.DisposeAsync();
    }

    private static async Task SeedDefinitionsAndCatalogsAsync(ApiFactory factory, Guid tenantId, int count,
        Guid? publisher, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var index = 1; index <= count; index++)
            {
                var catalog = FormCatalog.CreateManual($"Catálogo {index:D4}", null, FormCatalogValueType.Text);
                var question = new FormDraftQuestionInput(null, FormQuestionType.Choice, "Opción", null, false,
                    null, null, null, null, catalog.Id, null, []);
                var form = FormDefinition.Create($"Formulario {index:D4}", $"F{index:D4}", FormAudience.Both, "Enviar",
                    [question], []).Value;
                var state = FormDefinitionState.Create(form.Id);
                db.AddRange(catalog, form, state);
                if (publisher is not { } owner || index % 2 != 0) continue;

                // Ambas páginas mezclan borradores y publicaciones para medir también la carga de versiones activas.
                db.Add(FormCatalogItem.Create(catalog, 0, "ejemplo", "Ejemplo", null, null, isActive: true, position: 0).Value);
                state.LockPrefix(StartUtc);
                var version = FormVersion.Seal(form, 1, owner, StartUtc).Value;
                var publication = FormPublication.Create(form.Id, version.Id, owner, StartUtc);
                Assert.True(publication.BeginPreparing().IsSuccess);
                Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
                db.AddRange(version, publication);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    internal sealed record ListQuery(HttpMethod Method, string Path, string Table, int TotalCount);
    internal sealed record Read(string Sql, NpgsqlParameter[] Parameters);

    private sealed class SqlCapture : DbCommandInterceptor
    {
        private readonly List<Read> reads = [];
        private readonly HttpContextAccessor http = new();

        internal Read[] Take()
        {
            lock (reads)
            {
                Read[] result = [.. reads];
                reads.Clear();
                return result;
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Record(command);
            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command)
        {
            if (http.HttpContext?.Request.Path.StartsWithSegments(FormsTestData.Forms) != true
                || !command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                return;

            lock (reads)
                reads.Add(new(command.CommandText,
                    [.. command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone())]));
        }
    }
}
