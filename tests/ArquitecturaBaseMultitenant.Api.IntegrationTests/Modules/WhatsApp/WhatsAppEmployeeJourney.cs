using ArquitecturaBaseMultitenant.Domain.Authorization;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Una organización que prendió «WhatsApp de los empleados» y sus empleados, con sesiones y teléfonos verificados reales.</summary>
internal sealed record WhatsAppEmployeeJourney(ApiFactory Factory, WebApplicationFactory<Program> Host, HttpClient Owner, Guid Tenant, string Number)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static IReadOnlyDictionary<string, string> Settings { get; } =
        new Dictionary<string, string> { ["Assistant:Channel:PersonQuestionsEnabled"] = "true" };

    internal sealed record Employee(HttpClient Client, Guid UserId, Guid MemberId, string Phone, Guid PhoneId);

    internal static async Task<WhatsAppEmployeeJourney> StartAsync(ApiFactory factory, WebApplicationFactory<Program> host, bool enable = true)
    {
        var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await AssistantTestData.EnableAsync(factory, tenant);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        connected.EnsureSuccessStatusCode();
        var journey = new WhatsAppEmployeeJourney(factory, host, owner, tenant, number);
        if (enable) await journey.EnableEmployeesAsync(true);
        return journey;
    }

    internal Task EnableEmployeesAsync(bool enabled) => InTenantAsync(async db =>
    {
        var platform = await db.Set<AssistantPlatformSettings>().SingleAsync(Ct);
        var settings = await db.Set<AssistantOrganizationSettings>().SingleOrDefaultAsync(Ct);
        if (settings is null) db.Add(settings = AssistantOrganizationSettings.Create());
        settings.Update(settings.Mode, platform.DefaultModelId, platform.Effort, settings.DailyMessageLimit, null, settings.RetentionDays,
            employeeWhatsAppEnabled: enabled);
    });

    /// <summary>Quien entró por una invitación no tiene espacio Personal: por eso <paramref name="personal"/> viene en false.</summary>
    internal async Task<Employee> EmployeeAsync(string[] permissions, bool personal = false)
    {
        var client = WhatsAppAttentionJourney.Client(Host);
        var account = await AccountJourney.RegisterAsync(Host, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(Factory, Tenant, account.UserId, Ct);
        await GrantAsync(memberId, permissions);
        if (!personal) await LeavePersonalAsync(account.UserId);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var phoneId = await AddPhoneAsync(account.UserId, phone);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, Tenant);
        return new(client, account.UserId, memberId, phone, phoneId);
    }

    /// <summary>Un rol nuevo con esos permisos; devuelve la asignación, para quitársela.</summary>
    internal async Task<Guid> GrantAsync(Guid memberId, params string[] permissions)
    {
        var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
        var assignment = RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value;
        await InTenantAsync(db => { db.AddRange(role, assignment); return Task.CompletedTask; });
        return assignment.Id;
    }

    internal async Task<Guid> AddPhoneAsync(Guid userId, string phone)
    {
        var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
        method.Verify(Factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        await InTenantAsync(db => { db.Add(method); return Task.CompletedTask; });
        return method.Id;
    }

    internal async Task ReceiveAsync(Employee employee, string text)
    {
        using var anonymous = WhatsAppAttentionJourney.Client(Host);
        await WhatsAppAttentionJourney.ReceiveAsync(Host, anonymous, Number, employee.Phone, text, Ct);
    }

    internal static async Task<JsonElement> StateAsync(HttpClient client, string path = "/api/me/whatsapp/assistant")
    {
        using var response = await client.GetAsync(path, Ct);
        return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }

    internal static async Task<HttpResponseMessage> AllowAsync(Employee employee, bool allowed = true, Guid? phoneId = null)
    {
        var notice = (await StateAsync(employee.Client)).GetProperty("noticeVersion").GetString();
        return await employee.Client.PutAsJsonAsync("/api/me/whatsapp/assistant",
            new { phoneId = phoneId ?? employee.PhoneId, allowed, noticeVersion = allowed ? notice : null }, Ct);
    }

    internal Task InTenantAsync(Func<ApplicationDbContext, Task> work) => InTenantAsync(Tenant, work);

    internal async Task InTenantAsync(Guid tenant, Func<ApplicationDbContext, Task> work)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await work(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private async Task LeavePersonalAsync(Guid userId)
    {
        Guid personal;
        await using (var scope = Host.Services.CreateAsyncScope())
            personal = (await scope.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(userId, Ct))
                .Single(row => row.Kind == TenantKind.Personal).TenantId;
        await InTenantAsync(personal, async db =>
            Assert.True((await db.Members.SingleAsync(row => row.TenantId == personal && row.UserId == userId, Ct)).Remove().IsSuccess));
    }
}
