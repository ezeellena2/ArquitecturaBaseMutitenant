using System.Diagnostics;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// KAN-725: una sentencia de un pedido HTTP se corta en el servidor al pasar su tiempo máximo y responde
/// <c>General.QueryTimeout</c>; un trabajo de fondo, sin pedido, conserva el valor del rol aunque reciba la misma conexión del pool.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class RequestStatementTimeoutTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_statement_over_the_timeout_is_cut_with_its_problem_and_the_connection_keeps_working()
    {
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Database:Timeouts:RequestStatementSeconds", "1"));
        using var client = host.CreateClient();

        var watch = Stopwatch.StartNew();
        using var slow = await client.GetAsync("/test/slow-query/4000", Ct);
        watch.Stop();
        using var document = JsonDocument.Parse(await slow.Content.ReadAsStringAsync(Ct));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, slow.StatusCode);
        Assert.Equal("General.QueryTimeout", document.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("traceId").GetString()));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3.5), $"The statement ran {watch.Elapsed} instead of being cut at 1 s.");

        using var quick = await client.GetAsync("/test/slow-query/10", Ct);
        Assert.Equal(HttpStatusCode.NoContent, quick.StatusCode);
    }

    [Fact]
    public async Task A_route_that_declares_long_running_statements_gets_the_wider_timeout_and_a_common_one_does_not()
    {
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Timeouts:RequestStatementSeconds", "1");
            builder.UseSetting("Database:Timeouts:LongRequestStatementSeconds", "5");
        });
        using var client = host.CreateClient();

        using var common = await client.GetAsync("/test/slow-query/2000", Ct);
        using var wide = await client.GetAsync("/test/slow-query/long/2000", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, common.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, wide.StatusCode);
    }

    [Fact]
    public void Only_the_spreadsheet_exports_and_imports_widen_the_request_timeout()
    {
        var widened = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<ILongRunningStatementsMetadata>() is not null)
            .Select(endpoint => $"{endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Single()} /{endpoint.RoutePattern.RawText?.TrimStart('/')}")
            .Where(route => !route.Contains("test/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        // Un listado nunca amplía el tope: solo las rutas que leen o escriben una planilla entera, con su tope de filas.
        Assert.Equal(
        [
            "GET /api/organization/forms/catalogs/{id:guid}/export",
            "POST /api/organization/forms/catalogs/{id:guid}/imports",
            "POST /api/organization/forms/catalogs/{id:guid}/imports/previews",
            "POST /api/organization/forms/{id:guid}/records/export",
            "POST /api/organization/whatsapp/contacts/import",
            "POST /api/organization/whatsapp/contacts/import/preview",
        ], widened);
    }

    [Fact]
    public async Task A_pooled_connection_that_served_a_request_gives_the_role_default_back_to_background_work()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = true,
            MaxPoolSize = 1,
            ApplicationName = $"statement-timeout-{Guid.NewGuid():N}",
        }.ConnectionString;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] = connectionString,
                [$"{DatabaseTimeoutOptions.SectionName}:RequestStatementSeconds"] = "1",
            })
            .Build();
        var collection = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddLogging()
            .AddPersistence(configuration);
        collection.AddOptions<DatabaseTimeoutOptions>().BindConfiguration(DatabaseTimeoutOptions.SectionName);
        await using var services = collection.BuildServiceProvider();
        var accessor = services.GetRequiredService<IHttpContextAccessor>();

        var request = await RunAsync(services, accessor, new DefaultHttpContext());
        var background = await RunAsync(services, accessor, null);

        // La misma conexión física: el tope del pedido no se hereda.
        Assert.Equal(request.BackendPid, background.BackendPid);
        Assert.Equal("1s", request.StatementTimeout);
        Assert.Equal(PostgresErrorCodes.QueryCanceled, request.SleepError);
        Assert.Equal(await RoleDefaultAsync(connectionString), background.StatementTimeout);
        Assert.Null(background.SleepError);
    }

    private static async Task<(int BackendPid, string StatementTimeout, string? SleepError)> RunAsync(
        IServiceProvider services, IHttpContextAccessor accessor, HttpContext? httpContext)
    {
        accessor.HttpContext = httpContext;
        try
        {
            await using var scope = services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.Database.OpenConnectionAsync(Ct);
            var (backendPid, statementTimeout) = await ReadSessionAsync(context);
            try
            {
                await context.Database.ExecuteSqlAsync($"SELECT pg_sleep(1.5)", Ct);
                return (backendPid, statementTimeout, null);
            }
            catch (PostgresException exception)
            {
                return (backendPid, statementTimeout, exception.SqlState);
            }
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    private static async Task<(int BackendPid, string StatementTimeout)> ReadSessionAsync(ApplicationDbContext context)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT pg_backend_pid(), current_setting('statement_timeout')";
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetInt32(0), reader.GetString(1));
    }

    private static async Task<string> RoleDefaultAsync(string connectionString)
    {
        var unpooled = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
        await using var connection = new NpgsqlConnection(unpooled);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SHOW statement_timeout", connection);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }
}
