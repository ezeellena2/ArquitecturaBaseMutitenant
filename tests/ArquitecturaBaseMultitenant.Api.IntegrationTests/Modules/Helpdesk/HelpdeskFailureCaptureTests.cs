using System.Net;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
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
        await using var host = HelpdeskTestHost.Installed(database).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IHelpdeskRequestQueryService>(_ => throw new InvalidOperationException(Hidden));
            services.AddScoped<IPlatformHelpdeskService>(_ => throw new InvalidOperationException(Hidden));
        }));
        using var client = Client();
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Fallas");
        using var platform = Client();
        var account = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Helpdesk.Read], Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        for (var i = 0; i < 2; i++) await FailAsync(client, "/api/organization/helpdesk/requests");
        await FailAsync(platform, "/api/platform/helpdesk/requests");
        var logger = host.Services.GetRequiredService<ILogger<RoleService>>();
        await host.Services.GetRequiredService<TenantJobRunner>().RunForTenantAsync(tenant, (_, _) =>
        {
            ExceptionLog.Write(logger, Hidden, new TimeoutException(Hidden));
            return Task.CompletedTask;
        }, Ct);
        // Fuera de un pedido o un trabajo no se sabe de quién es: queda solo en el registro técnico.
        ExceptionLog.Write(logger, Hidden, new ArithmeticException(Hidden));

        var rows = await WaitAsync(3);
        var request = Assert.Single(rows, row => row.OrganizationId == tenant && row.Category == typeof(GlobalExceptionHandler).FullName);
        Assert.Equal((2, typeof(InvalidOperationException).FullName), (request.Occurrences, request.ExceptionType));
        var work = Assert.Single(rows, row => row.OrganizationId == tenant && row.Category == typeof(RoleService).FullName);
        Assert.Equal((1, typeof(TimeoutException).FullName), (work.Occurrences, work.ExceptionType));
        var own = Assert.Single(rows, row => row.OrganizationId is null);
        Assert.Equal((1, typeof(GlobalExceptionHandler).FullName), (own.Occurrences, own.Category));
        // Sin la salida a Jira habilitada, las fallas quedan en la aplicación.
        Assert.All(rows, row => Assert.Null(row.CreationStartedAtUtc));

        HttpClient Client() => host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        async Task<HelpdeskIncident[]> WaitAsync(int count)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            stop.CancelAfter(TimeSpan.FromSeconds(45));
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            while (true)
            {
                var found = await db.Set<HelpdeskIncident>().AsNoTracking().Take(10).ToArrayAsync(stop.Token);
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
