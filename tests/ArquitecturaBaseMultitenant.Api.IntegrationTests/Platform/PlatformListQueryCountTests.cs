using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>
/// Los listados de Plataforma hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada organización nace con su Dueño, y cada Dueño con su correo y su
/// membresía, que es lo que muestran las filas de cuentas y organizaciones.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformListQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/platform/modules/requests/paged")]
    public async Task Module_requests_without_orders_keep_a_constant_query_count()
    {
        const string path = "/api/platform/modules/requests/paged";
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var viewer = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, viewer.UserId, ["platform.modules.read"], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await ConstantQueryCount.AssertEmptyAsync(recorder, "GET " + path, client, path, Ct);
    }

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

    [Fact]
    [ConstantQueryRoute("GET /api/platform/scheduled-jobs/runs")]
    public async Task Job_history_contract_needs_the_same_queries_with_or_without_filters()
    {
        const string path = "/api/platform/scheduled-jobs/runs";
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Jobs.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        const string id = "invitations.retention";
        await using var scope = factory.Services.CreateAsyncScope();
        var runs = scope.ServiceProvider.GetRequiredService<IScheduledJobRunService>();
        long number = 0;
        for (var row = 0; row < 11; row++)
        {
            number = (await runs.StartAsync(id, Ct)).Value.Number;
            Assert.True((await runs.FinishAsync(number, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
                FailedScopes: 1), Ct)).IsSuccess);
        }

        await ConstantQueryCount.AssertAsync(recorder, "GET " + path,
            () => ReadAsync($"?jobId={id}&number={number}&attention=true", 1),
            () => ReadAsync(string.Empty, 10));

        recorder.Take();
        using var list = await client.GetAsync("/api/platform/scheduled-jobs", Ct);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var commands = recorder.Take();
        Assert.Single(commands, query => query.Sql.Contains("hangfire.hash", StringComparison.Ordinal));
        Assert.Equal(2, commands.Count(query => query.Sql.Contains("ScheduledJobRuns", StringComparison.Ordinal)));
        Assert.Single(commands, query => query.Sql.Contains("ScheduledJobPolicies", StringComparison.Ordinal));

        async Task ReadAsync(string query, int rows)
        {
            using var response = await client.GetAsync(path + query, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var page = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(Ct));
            Assert.Equal(rows, page.RootElement.GetProperty("items").GetArrayLength());
        }
    }

    [Fact]
    [ConstantQueryRoute("GET /api/platform/audit")]
    [ConstantQueryRoute("GET /api/platform/audit/organizations/paged")]
    [ConstantQueryRoute("GET /api/platform/recoveries/paged")]
    [ConstantQueryRoute("GET /api/platform/tenants/{id}/domains/paged")]
    [ConstantQueryRoute("GET /api/platform/tenants/{id}/history")]
    public async Task Platform_audit_recovery_domain_and_history_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var prefix = Guid.NewGuid().ToString("N")[..8];
        var tenantId = await SeedActivityAsync(operatorAccount.UserId, prefix);

        // La auditoría va primero: lo que sigue suma eventos del operador, y sus páginas tienen que mezclar eventos e ingresos.
        (string Route, string Path, string SizeParameter)[] lists =
        [
            ("GET /api/platform/audit", $"/api/platform/audit?period=all&accountId={operatorAccount.UserId:D}", "limit"),
            ("GET /api/platform/audit/organizations/paged", $"/api/platform/audit/organizations/paged?period=all&search={prefix}", "pageSize"),
            ("GET /api/platform/recoveries/paged", $"/api/platform/recoveries/paged?search={prefix}", "pageSize"),
            ("GET /api/platform/tenants/{id}/history", $"/api/platform/tenants/{tenantId:D}/history", "limit"),
            ("GET /api/platform/tenants/{id}/domains/paged", $"/api/platform/tenants/{tenantId:D}/domains/paged", "pageSize"),
        ];
        foreach (var (route, path, sizeParameter) in lists)
            await ConstantQueryCount.AssertAsync(recorder, route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct, sizeParameter));
    }

    // 110 organizaciones con un evento cada una, para el selector de la auditoría y los pedidos de recuperación; y una
    // organización aparte con 110 dominios y 110 eventos, intercalados con 110 ingresos del operador.
    private async Task<Guid> SeedActivityAsync(Guid operatorId, string prefix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var main = Tenant.CreateBusiness($"Actividad {prefix}", requiresApproval: false);
        Assert.True(main.Activate().IsSuccess);
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(main.Id);
        await work.ExecuteInTransactionAsync(_ =>
        {
            db.Add(main);
            for (var index = 1; index <= Count; index++)
            {
                var other = Tenant.CreateBusiness($"{prefix} {index:D3}", requiresApproval: false);
                Assert.True(other.Activate().IsSuccess);
                var recovery = AccountRecoveryRequest.Submit(Guid.CreateVersion7(), LoginMethodType.Email,
                    $"antes-{prefix}-{index:D3}@example.test",
                    Email.Create($"despues-{prefix}-{index:D3}@example.test").Value, operatorId, nowUtc.AddMinutes(-index));
                db.AddRange(other,
                    SecurityEvent.ForTenantAdministration(SecurityEventType.OrganizationSuspended, operatorId, other.Id,
                        "Prueba de consultas", nowUtc.AddHours(-1).AddSeconds(-index)),
                    SecurityEvent.ForTenantAdministration(SecurityEventType.OrganizationSuspended, operatorId, main.Id,
                        "Prueba de consultas", nowUtc.AddSeconds(-60 - (index * 2))),
                    LoginAudit.Success(operatorId, LoginAuditMethod.Code, nowUtc.AddSeconds(-61 - (index * 2))),
                    TenantDomain.Create(main.Id, OrganizationEmailDomain.Create($"d{index:D3}-{main.Id:N}.example").Value,
                        $"token-{index:D3}", nowUtc).Value,
                    // Ya avisados: la base es compartida y el aviso sale de a 50, así que dejarían sin turno al pedido de otra prueba.
                    recovery, AccountRecoveryNotice.Complete(recovery.Id, nowUtc));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return main.Id;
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
