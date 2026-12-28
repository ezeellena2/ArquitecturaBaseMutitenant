using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>VP-12: 500 administradores, una consulta por lote y ningún correo ajeno, duplicado o con el motivo interno.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModuleRequestNoticeTests(ApiFactory factory)
{
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_query_loads_the_whole_contact_batch_and_only_safe_emails_receive_the_decision()
    {
        var sql = new QueryCounter();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql))));
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var clock = services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;
        var tenant = Tenant.CreateBusiness("Avisos de módulos", false);
        Assert.True(tenant.Activate().IsSuccess);
        var users = Enumerable.Range(0, 504).Select(index =>
            ApplicationUser.Create(null, index == 1 ? "en-US" : "es-AR", Zone).Value).ToArray();
        var other = Tenant.CreateBusiness("Otra organización", false);
        Assert.True(other.Activate().IsSuccess);
        var emails = users.Select(user => LoginMethod.CreateEmail(user.Id,
            Email.Create($"{user.Id:N}@example.test").Value)).ToArray();
        foreach (var method in emails)
        {
            Assert.True(method.Verify(now).IsSuccess);
            Assert.True(method.MakePrimary().IsSuccess);
        }
        emails[0].AssignManagedByOrganization(other.Id);
        emails[503].AssignManagedByOrganization(other.Id);
        var unverified = LoginMethod.CreateEmail(users[503].Id, Email.Create($"propio-{users[503].Id:N}@example.test").Value);
        var fallback = LoginMethod.CreateEmail(users[0].Id, Email.Create($"propio-{users[0].Id:N}@example.test").Value);
        Assert.True(fallback.Verify(now).IsSuccess);
        var google = LoginMethod.CreateGoogle(users[1].Id, Guid.NewGuid().ToString("N"), Email.Create("alternativo@example.test").Value);
        Assert.True(google.Verify(now).IsSuccess);
        var phone = LoginMethod.CreatePhone(users[500].Id, PhoneNumber.Create("+5491155566778").Value);
        Assert.True(phone.Verify(now).IsSuccess);
        Assert.True(phone.MakePrimary().IsSuccess);
        emails[500] = phone;
        Assert.True(users[501].Suspend().IsSuccess);
        await work.ExecuteInTransactionAsync(_ =>
        {
            db.Users.AddRange(users);
            db.LoginMethods.AddRange(emails);
            db.LoginMethods.AddRange(fallback, google, unverified);
            services.GetRequiredService<ITenantRepository>().Add(other);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await work.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                TenantSettings.Create("es-AR", Zone, "ARS"), users.Select(user => user.Id).ToArray(), users[0].Id);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        await work.ExecuteInTransactionAsync(async ct =>
        {
            var role = await db.Roles.SingleAsync(row => row.Name == SystemRoles.TenantAdmin, ct);
            var members = await db.Members.Where(row => row.UserId != users[0].Id).ToArrayAsync(ct);
            foreach (var member in members)
                db.RoleAssignments.Add(RoleAssignment.Assign(member.Id, role.Id, role.Scope, role.CompanyId, null).Value);
            Assert.True(members.Single(row => row.UserId == users[502].Id).Remove().IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        sql.Target = db;
        sql.Reset();
        var contacts = await services.GetRequiredService<IMemberNoticeReader>().ListNoticeContactsAsync(Permissions.Modules.Manage, Ct);
        Assert.Equal(1, sql.Count);
        Assert.Equal(500, contacts.Select(row => row.UserId).Distinct().Count());
        Assert.DoesNotContain(contacts, row => row.UserId == users[503].Id);
        var request = ModuleRequest.Create(tenant.Id, "testwidgets", users[0].Id, now);
        Assert.True(request.Approve(Guid.NewGuid(), now, "MARCA-PRIVADA", new DateOnly(2027, 3, 31)).IsSuccess);
        var organization = new TenantRow(tenant.Id, TenantKind.Business, TenantStatus.Active, tenant.Name);
        var notifier = services.GetRequiredService<ModuleRequestNotifier>();
        await work.ExecuteInTransactionAsync(async ct =>
        {
            await notifier.NotifyAsync(request, organization with { Status = TenantStatus.Suspended }, Zone, false, ct);
            await notifier.NotifyAsync(request, organization, Zone, false, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var ids = users.Select(user => user.Id).ToArray();
        var messages = await db.OutboxMessages.AsNoTracking().Where(row => row.UserId != null && ids.Contains(row.UserId.Value)).ToListAsync(Ct);
        Assert.Equal(500, messages.Count);
        var protector = services.GetRequiredService<IPayloadProtector>();
        var byUser = messages.ToDictionary(row => row.UserId!.Value,
            row => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!);
        Assert.Equal(fallback.Value, byUser[users[0].Id].To);
        Assert.DoesNotContain(users[503].Id, byUser.Keys);
        Assert.Equal(emails[1].Value, byUser[users[1].Id].To);
        Assert.Contains("31/03/2027", byUser[users[0].Id].TextBody);
        Assert.Contains("03/31/2027", byUser[users[1].Id].TextBody);
        Assert.All(byUser.Values, message => Assert.DoesNotContain("MARCA-PRIVADA", message.TextBody + message.HtmlBody));
    }
}
