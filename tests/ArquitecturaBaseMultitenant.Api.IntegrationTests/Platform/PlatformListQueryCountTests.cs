using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>
/// Las cuentas y las organizaciones de Plataforma hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada organización nace con su Dueño, y cada Dueño con su correo y su
/// membresía, que es lo que muestran las dos filas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformListQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/platform/accounts/paged")]
    [ConstantQueryRoute("GET /api/platform/tenants/paged")]
    public async Task Platform_account_and_organization_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.Reduced, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await SeedAsync();

        foreach (var (route, path) in new[]
                 {
                     ("GET /api/platform/accounts/paged", "/api/platform/accounts/paged"),
                     ("GET /api/platform/tenants/paged", "/api/platform/tenants/paged"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    private async Task SeedAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var provisioner = services.GetRequiredService<TenantSpaceProvisioner>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var prefix = Guid.NewGuid().ToString("N")[..8];
        for (var index = 1; index <= Count; index++)
        {
            var user = ApplicationUser.Create($"Dueño {index:D3} {prefix}", "es-AR", Zone, nowUtc).Value;
            var method = LoginMethod.CreateEmail(user.Id, Email.Create($"duenio{index:D3}-{prefix}@example.test").Value);
            method.Verify(nowUtc);
            Assert.True(method.MakePrimary().IsSuccess);
            user.Email = method.Value;
            var tenant = Tenant.CreateBusiness($"Organización {index:D3} {prefix}", requiresApproval: false);
            Assert.True(tenant.RecordRegistration(user.Id, TenantRegistrationSource.SelfService, nowUtc).IsSuccess);
            Assert.True(tenant.Activate().IsSuccess);
            await work.ExecuteInTransactionAsync(_ =>
            {
                db.AddRange(user, method);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            using (services.GetRequiredService<ITenantScope>().Enter(tenant.Id))
                await work.ExecuteInTransactionAsync(_ =>
                {
                    provisioner.Stage(tenant, TenantSettings.Create("es-AR", Zone, "ARS"), [user.Id], user.Id);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
        }
    }
}
