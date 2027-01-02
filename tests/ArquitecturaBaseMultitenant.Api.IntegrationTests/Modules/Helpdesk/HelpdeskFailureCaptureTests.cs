using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La app tal como se instala captura sus propias fallas, sin fuentes de prueba: pedidos, trabajos de fondo y Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskFailureCaptureTests
{
    private const string Hidden = "dato-privado@example.test";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Installed_app_records_each_failure_once_with_its_owner_and_without_its_message()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var entered = Guid.Empty;
        await using var host = HelpdeskTestHost.Installed(database).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            // El servicio anota la falla y después la anota quien maneja el error: es una sola.
            services.AddScoped<IHelpdeskRequestQueryService>(provider =>
            {
                var error = new InvalidOperationException(Hidden);
                ExceptionLog.Write(provider.GetRequiredService<ILogger<RoleService>>(), Hidden, error);
                throw error;
            });
            // El operador entró a la organización y la falla sigue siendo de Plataforma.
            services.AddScoped<IPlatformHelpdeskService>(provider =>
            {
                provider.GetRequiredService<ITenantScope>().Enter(entered);
                throw new InvalidOperationException(Hidden);
            });
            services.AddScoped<IDataExportService>(_ => throw new NotSupportedException(Hidden));
        }));
        using var client = Client();
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Fallas");
        entered = tenant;
        using var platform = Client();
        var account = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Helpdesk.Read], Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        using var personal = Client();
        await AccountJourney.RegisterAsync(host, personal, Ct);
        await AccountJourney.AuthorizeAsync(personal, "consumer", Ct);

        for (var i = 0; i < 2; i++) await FailAsync(client, "/api/organization/helpdesk/requests");
        await FailAsync(platform, "/api/platform/helpdesk/requests");
        var logger = host.Services.GetRequiredService<ILogger<RoleService>>();
        var runner = host.Services.GetRequiredService<TenantJobRunner>();
        await runner.RunForTenantAsync(tenant, (_, _) => LogAsync<TimeoutException>(), Ct);
        await runner.RunInResolvedScopeAsync(tenant, async (_, _) =>
        {
            await LogAsync<DivideByZeroException>();
            return Result.Success();
        }, Ct);
        // Un proceso de Plataforma abre otro ámbito y recién ahí entra a la organización, como un turno del Asistente.
        await runner.RunInScopeAsync(null, async (_, _) =>
        {
            await using (var inner = host.Services.CreateAsyncScope())
            {
                inner.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
                await LogAsync<FormatException>();
            }
            await using (var actor = host.Services.CreateAsyncScope())
            using (actor.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant))
                await LogAsync<OverflowException>();
        }, Ct);
        await runner.RunInScopeAsync(null, (_, _) => LogAsync<ArithmeticException>(), Ct);
        await FailAsync(personal, $"/api/me/data-export/{Guid.NewGuid()}/download");

        var rows = await WaitAsync(8);
        var request = Assert.Single(rows, row => row.OrganizationId == tenant && row.ExceptionType == typeof(InvalidOperationException).FullName);
        Assert.Equal((2, typeof(RoleService).FullName), (request.Occurrences, request.Category));
        foreach (var type in new[] { typeof(TimeoutException), typeof(DivideByZeroException), typeof(FormatException), typeof(OverflowException) })
            Assert.Equal(1, Assert.Single(rows, row => row.OrganizationId == tenant && row.ExceptionType == type.FullName).Occurrences);
        foreach (var type in new[] { typeof(InvalidOperationException), typeof(ArithmeticException), typeof(NotSupportedException) })
            Assert.Equal(1, Assert.Single(rows, row => row.OrganizationId is null && row.ExceptionType == type.FullName).Occurrences);
        // Sin la salida a Jira habilitada, las fallas quedan en la aplicación.
        Assert.All(rows, row => Assert.Null(row.CreationStartedAtUtc));

        Task LogAsync<T>() where T : Exception, new()
        {
            ExceptionLog.Write(logger, Hidden, new T());
            return Task.CompletedTask;
        }

        HttpClient Client() => host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        async Task<HelpdeskIncident[]> WaitAsync(int count)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            stop.CancelAfter(TimeSpan.FromSeconds(45));
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            while (true)
            {
                var found = await db.Set<HelpdeskIncident>().AsNoTracking().Take(20).ToArrayAsync(stop.Token);
                if (found.Length >= count && found.Sum(row => row.Occurrences) >= count + 1) return found;
                await Task.Delay(100, stop.Token);
            }
        }
    }

    private static async Task FailAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain(Hidden, await response.Content.ReadAsStringAsync(Ct));
    }
}
