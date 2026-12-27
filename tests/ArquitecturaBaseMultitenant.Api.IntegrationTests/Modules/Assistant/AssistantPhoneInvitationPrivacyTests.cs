using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// E1a · A5: a quien se invitó solo por teléfono las lecturas de Usuarios, Empresas y Roles lo nombran «invitado por teléfono»:
/// ni los datos ni las etiquetas que se le anotan llevan el número, y sigue anotado por su miembro.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantPhoneInvitationPrivacyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task No_read_of_people_carries_the_phone_of_someone_invited_only_by_phone()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = "assistant-phone-privacy",
            ["WhatsApp:AccessToken"] = "fixture-token",
            ["WhatsApp:AllowedCountries:0"] = "AR",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(WhatsAppIdentityTestTransport.BlockExternalSender));
        using var client = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Teléfonos", Ct);
        var role = Role.Create("Vendedor por teléfono", null, RoleScope.SpecificCompany, companyId,
            [Permissions.Company.Members.Read]).Value;
        using (var setup = factory.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(role);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        var phone = WhatsAppAttentionJourney.NewPhone();
        using (var imported = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/phone-imports",
            new { phones = new[] { new { country = "AR", number = phone } }, companyId, roleIds = new[] { role.Id }, consentConfirmed = true }, Ct))
            Assert.True(imported.StatusCode == HttpStatusCode.OK, await imported.Content.ReadAsStringAsync(Ct));
        var users = await WhatsAppAttentionJourney.JsonAsync(await client.GetAsync("/api/users/paged?pageSize=50", Ct), Ct);
        var invited = Assert.Single(users.GetProperty("items").EnumerateArray(), row => row.GetProperty("phone").GetString() == phone);
        // La pantalla lo sigue nombrando por su teléfono: solo cambia lo que recibe la IA.
        Assert.Equal(phone, invited.GetProperty("displayName").GetString());
        var memberId = invited.GetProperty("memberId").GetGuid();

        using var actorHost = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(owner.UserId)))));
        using var scope = actorHost.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var sources = scope.ServiceProvider.GetServices<IReadCapabilitySource>().ToArray();

        (string Key, object Arguments)[] reads =
        [
            ("org_users", new { page = 1, pageSize = 20 }),
            ("org_user", new { memberId }),
            ("org_find_person", new { search = phone, page = 1, pageSize = 20 }),
            ("org_invitations", new { status = "Pending", page = 1, pageSize = 20 }),
            ("org_company_members", new { companyId, page = 1, pageSize = 20 }),
            ("org_role_members", new { roleId = role.Id, page = 1, pageSize = 20 }),
        ];
        foreach (var (key, arguments) in reads)
        {
            var source = sources.Single(row => row.Capabilities.Any(capability => capability.Key == key));
            var result = await source.ExecuteAsync(source.Capabilities.Single(capability => capability.Key == key),
                new CapabilityArguments(JsonSerializer.SerializeToElement(arguments)), Ct);
            Assert.True(result.IsSuccess, key + ": " + (result.IsFailure ? result.Error.Code : ""));
            var projection = result.Value.AssistantProjection!;
            var data = JsonSerializer.Serialize(projection.Data, JsonSerializerOptions.Web);

            Assert.True(!data.Contains(phone[1..], StringComparison.Ordinal), key + ": " + data);
            Assert.True(data.Contains("\"invitedByPhone\":true", StringComparison.Ordinal), key + ": " + data);
            Assert.DoesNotContain(projection.SubjectLabels, label => label.Contains(phone[1..], StringComparison.Ordinal));
            Assert.Contains(memberId, projection.SubjectMemberIds);
        }
    }

    private sealed class Actor(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Business;
    }
}
