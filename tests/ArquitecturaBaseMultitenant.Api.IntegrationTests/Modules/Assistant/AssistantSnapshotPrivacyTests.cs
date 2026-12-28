using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// E1a · A5: privacidad de las proyecciones enviadas al modelo y de las instantáneas guardadas: la baja de una cuenta y la
/// invitación cancelada dejan de nombrarse en la exportación, cada una con su marca; ninguna proyección incluye teléfonos ni
/// identificación fiscal; y las preguntas 1, 3, 4 y 9 devuelven al modelo los datos completos de su pantalla con <c>partial</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantSnapshotPrivacyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Después de pedir la baja de una cuenta citada por <c>org_user</c> (con su nombre y correo), la conversación guardada
    /// informa cuenta borrada y su exportación reemplaza tanto el nombre como el correo por <c>[Cuenta borrada]</c>.
    /// </summary>
    [Fact]
    public async Task Account_deletion_redacts_display_name_and_email_from_saved_conversation_and_export()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        session.Provider.Release();
        var tenantId = session.TenantId!.Value;

        using var targetClient = AssistantTurnTestSession.NewClient(session.Host);
        var target = await RegisterWithNameAsync(session.Host, targetClient, "Sofía Privada A5");
        var targetMemberId = await OrganizationJourney.AddActiveMemberAsync(session.Host, tenantId, target.UserId, Ct);

        session.Provider.ToolKey = "org_user";
        session.Provider.ToolArguments = new Dictionary<string, object?> { ["memberId"] = targetMemberId.ToString("D") };
        session.Provider.ReplyText = $"La persona es Sofía Privada A5 ({target.Email.Value}).";

        var created = await CreateConversationAsync(session.Client, session.Path);
        Assert.Equal("done", (await SendMessageAsync(session.Client, session.Path, created, "¿Qué roles tiene Sofía?")).Event);
        await SaveConversationAsync(session.Client, session.Path, created);

        // Iniciar la baja de la cuenta citada (vencido el plazo de gracia y tomada la reserva).
        using (var scope = session.Host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var requested = await services.GetRequiredService<IUserRepository>().RequestDeletionAsync(
                    target.UserId, "Privacidad A5", now.AddDays(-31), 30, ct);
                Assert.True(requested.IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var claimed = await services.GetRequiredService<IAccountDeletionRepository>().ClaimAsync(
                    target.UserId, Guid.CreateVersion7(), now, now.AddMinutes(5), ct);
                Assert.True(claimed);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var loaded = await session.Client.GetFromJsonAsync<AssistantConversationResponse>(
            session.Path + $"/conversations/{created.Id:D}", AssistantTurnTestSession.Json, Ct);
        Assert.NotNull(loaded);
        Assert.True(loaded.Conversation.HasDeletedAccount);

        using var export = await session.Client.GetAsync(
            session.Path + $"/conversations/{created.Id:D}/export?format=markdown", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        var markdown = await export.Content.ReadAsStringAsync(Ct);
        Assert.Contains("[Cuenta borrada]", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Sofía Privada A5", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(target.Email.Value, markdown, StringComparison.Ordinal);
    }

    /// <summary>
    /// Después de revocar una invitación sin cuenta citada por <c>org_invitations</c>, la conversación guardada sigue igual y solo su
    /// exportación deja de nombrar el correo revocado.
    /// </summary>
    [Fact]
    public async Task Invitation_revocation_redacts_the_email_only_from_the_export()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        session.Provider.Release();
        var invitedEmail = $"revocada-a5-{Guid.NewGuid():N}@example.test";
        var invitationId = await InviteUserAsync(session.Client, invitedEmail);

        session.Provider.ToolKey = "org_invitations";
        session.Provider.ToolArguments = new Dictionary<string, object?> { ["status"] = "Pending", ["page"] = 1, ["pageSize"] = 10 };
        session.Provider.ReplyText = $"Invitación pendiente para {invitedEmail}.";

        var created = await CreateConversationAsync(session.Client, session.Path);
        Assert.Equal("done", (await SendMessageAsync(session.Client, session.Path, created, "¿Qué invitaciones pendientes hay?")).Event);
        await SaveConversationAsync(session.Client, session.Path, created);

        using (var revoked = await session.Client.DeleteAsync($"/api/users/invitations/{invitationId:D}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        var loaded = await session.Client.GetFromJsonAsync<AssistantConversationResponse>(
            session.Path + $"/conversations/{created.Id:D}", AssistantTurnTestSession.Json, Ct);
        Assert.NotNull(loaded);
        Assert.False(loaded.Conversation.HasDeletedAccount);

        using var export = await session.Client.GetAsync(
            session.Path + $"/conversations/{created.Id:D}/export?format=markdown", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        var markdown = await export.Content.ReadAsStringAsync(Ct);
        Assert.Contains("[Persona invitada]", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("[Cuenta borrada]", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(invitedEmail, markdown, StringComparison.Ordinal);
    }

    /// <summary>
    /// Preguntas 1, 3, 4 y 9 de la spec y regla de privacidad: ninguna proyección lleva teléfonos ni identificación fiscal;
    /// todas incluyen <c>partial: false</c>, sujetos anotados y los campos necesarios para responder.
    /// </summary>
    [Fact]
    public async Task Projections_answer_questions_1_3_4_9_and_never_expose_phones_or_tax_ids()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        session.Provider.Release();
        var tenantId = session.TenantId!.Value;
        const string secretPhone = "+5491155558899";
        const string secretTaxDigits = "30711223343";

        // Empresa con CUIT real válido en la organización.
        var companyId = await CreateCompanyWithTaxIdAsync(session.Client, "Delta Norte S.A.", "30-71122334-3");

        // Rol Vendedores (organización) y rol de empresa.
        var salesRoleId = await CreateRoleAsync(session.Host.Services, tenantId, "Vendedores",
            RoleScope.Organization, null, [Permissions.Users.Read, Permissions.Companies.Read]);
        var companyRoleId = await CreateRoleAsync(session.Host.Services, tenantId, "Operador Norte",
            RoleScope.SpecificCompany, companyId, [Permissions.Company.Members.Read]);

        // Tres personas para Q1 y Q4; Bruno además tiene teléfono verificado en su cuenta.
        var ana = await RegisterAndAddMemberAsync(session.Host, tenantId, "Ana Gómez", salesRoleId);
        var bruno = await RegisterAndAddMemberAsync(session.Host, tenantId, "Bruno Díaz", salesRoleId);
        var carla = await RegisterAndAddMemberAsync(session.Host, tenantId, "Carla Ruiz", salesRoleId);
        await AddVerifiedPhoneAsync(session.Host.Services, bruno.UserId, secretPhone);
        using (var addCompany = await AccountJourney.PostAsync(session.Client, $"/api/companies/{companyId:D}/members",
                   new { memberId = bruno.MemberId, roleIds = new[] { companyRoleId } }, Ct))
            Assert.Equal(HttpStatusCode.NoContent, addCompany.StatusCode);

        // Q3: dos invitaciones vencidas.
        var martaEmail = $"marta-{Guid.NewGuid():N}@example.test";
        var leoEmail = $"leo-{Guid.NewGuid():N}@example.test";
        await InviteExpiredAsync(session.Host.Services, session.Client, tenantId, martaEmail);
        await InviteExpiredAsync(session.Host.Services, session.Client, tenantId, leoEmail);

        // Q9: cambio de roles vía API para generar entrada de auditoría real sobre Bruno.
        var brunoHttp = await session.Client.GetFromJsonAsync<JsonElement>($"/api/users/{bruno.MemberId:D}", Ct);
        var brunoVersion = brunoHttp.GetProperty("version").GetUInt32();
        var viewerRoleId = await CreateRoleAsync(session.Host.Services, tenantId, "Solo consulta A5",
            RoleScope.Organization, null, [Permissions.Roles.Read]);
        using (var updated = await session.Client.PutAsJsonAsync($"/api/users/{bruno.MemberId:D}", new
        {
            roleIds = new[] { salesRoleId, viewerRoleId },
            companies = new[] { new { companyId, roleIds = new[] { companyRoleId } } },
            version = brunoVersion,
        }, Ct))
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        // Capturar actor Business real y ejecutar las herramientas como lo hace el turno.
        var actor = await AssistantExecutionActorTests.CaptureAsync(session.Client);
        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var bound = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(bound.IsSuccess, bound.Error.Code);

        using (services.GetRequiredService<IExecutionActorScope>().Enter(bound.Value))
        {
            var catalog = services.GetRequiredService<AssistantToolCatalog>();

            // Q1: org_role_members devuelve Ana, Bruno y Carla con correos y sujetos anotados.
            var q1 = await ExecuteProjectionAsync(catalog, "org_role_members", new { roleId = salesRoleId, page = 1, pageSize = 20 });
            Assert.Equal(3, q1.Json.GetProperty("totalCount").GetInt32());
            Assert.Contains("Ana Gómez", q1.Raw, StringComparison.Ordinal);
            Assert.Contains("Bruno Díaz", q1.Raw, StringComparison.Ordinal);
            Assert.Contains("Carla Ruiz", q1.Raw, StringComparison.Ordinal);
            Assert.Contains(bruno.Email, q1.Raw, StringComparison.Ordinal);
            Assert.Contains(ana.UserId, q1.Data.SubjectUserIds);
            Assert.Contains(bruno.UserId, q1.Data.SubjectUserIds);
            Assert.Contains(carla.UserId, q1.Data.SubjectUserIds);
            AssertNoSensitiveLeak(q1.Raw, secretPhone, secretTaxDigits);

            // Q3: org_invitations (Expired) devuelve los correos vencidos y anota sus MemberId.
            var q3 = await ExecuteProjectionAsync(catalog, "org_invitations", new { status = "Expired", page = 1, pageSize = 20 });
            Assert.Contains(martaEmail, q3.Raw, StringComparison.Ordinal);
            Assert.Contains(leoEmail, q3.Raw, StringComparison.Ordinal);
            Assert.True(q3.Data.SubjectMemberIds.Count >= 2);
            AssertNoSensitiveLeak(q3.Raw, secretPhone, secretTaxDigits);

            // Q4: org_user + org_roles devuelve roles de Bruno, empresa Delta Norte y permisos de cada rol.
            var q4User = await ExecuteProjectionAsync(catalog, "org_user", new { memberId = bruno.MemberId });
            Assert.Equal("Bruno Díaz", q4User.Json.GetProperty("displayName").GetString());
            Assert.Equal(bruno.Email, q4User.Json.GetProperty("email").GetString());
            Assert.Contains("Vendedores", q4User.Raw, StringComparison.Ordinal);
            Assert.Contains("Delta Norte S.A.", q4User.Raw, StringComparison.Ordinal);
            Assert.Contains("Operador Norte", q4User.Raw, StringComparison.Ordinal);
            Assert.Contains(bruno.UserId, q4User.Data.SubjectUserIds);
            AssertNoSensitiveLeak(q4User.Raw, secretPhone, secretTaxDigits);

            var q4Roles = await ExecuteProjectionAsync(catalog, "org_roles", new { roleId = salesRoleId, page = 1, pageSize = 10 });
            Assert.Contains(Permissions.Users.Read, q4Roles.Raw, StringComparison.Ordinal);
            AssertNoSensitiveLeak(q4Roles.Raw, secretPhone, secretTaxDigits);

            // Q9: org_audit con filtro category=roles muestra qué cambió, a quién afectó y anota actor y persona afectada.
            var q9 = await ExecuteProjectionAsync(catalog, "org_audit", new { category = "roles" });
            Assert.Contains("Bruno Díaz", q9.Raw, StringComparison.Ordinal);
            Assert.Contains("Solo consulta A5", q9.Raw, StringComparison.Ordinal);
            Assert.Contains(bruno.UserId, q9.Data.SubjectUserIds);
            AssertNoSensitiveLeak(q9.Raw, secretPhone, secretTaxDigits);

            // Empresas y ficha de empresa: nunca exponen identificación fiscal (CUIT).
            var companies = await ExecuteProjectionAsync(catalog, "org_companies", new { page = 1, pageSize = 20 });
            Assert.Contains("Delta Norte S.A.", companies.Raw, StringComparison.Ordinal);
            AssertNoSensitiveLeak(companies.Raw, secretPhone, secretTaxDigits);

            var company = await ExecuteProjectionAsync(catalog, "org_company", new { companyId });
            Assert.Equal("Delta Norte S.A.", company.Json.GetProperty("name").GetString());
            AssertNoSensitiveLeak(company.Raw, secretPhone, secretTaxDigits);

            var companyMembers = await ExecuteProjectionAsync(catalog, "org_company_members", new { companyId, page = 1, pageSize = 20 });
            Assert.Contains("Bruno Díaz", companyMembers.Raw, StringComparison.Ordinal);
            Assert.Contains(bruno.UserId, companyMembers.Data.SubjectUserIds);
            AssertNoSensitiveLeak(companyMembers.Raw, secretPhone, secretTaxDigits);

            // Uso del Asistente de la organización.
            var month = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var orgUsage = await ExecuteProjectionAsync(catalog, "org_assistant_usage", new { month, page = 1, pageSize = 20 });
            Assert.Equal(month, orgUsage.Json.GetProperty("month").GetString());
            AssertNoSensitiveLeak(orgUsage.Raw, secretPhone, secretTaxDigits);
        }
    }

    /// <summary>
    /// En Plataforma y Personal, las lecturas <c>platform_organizations</c> (con <c>createdAtUtc</c>),
    /// <c>platform_organization</c>, <c>platform_accounts</c>, <c>platform_account</c> y <c>my_organizations</c> (con
    /// <c>memberStatus</c>) devuelven proyecciones válidas con <c>partial: false</c> y sin teléfonos.
    /// </summary>
    [Fact]
    public async Task Platform_and_personal_projections_include_expected_fields_and_omit_phones()
    {
        await using var platform = await AssistantTurnTestSession.CreateAsync("platform");
        platform.Provider.Release();
        const string secretPhone = "+5491144447788";

        using var ownerClient = AssistantTurnTestSession.NewClient(platform.Host);
        var owner = await RegisterWithNameAsync(platform.Host, ownerClient, "Dueño Plataforma A5");
        await AddVerifiedPhoneAsync(platform.Host.Services, owner.UserId, secretPhone);
        var tenantId = await OrganizationJourney.StageAsync(platform.Host, owner, "Gamma S.A.", Ct);

        var platformActor = await AssistantExecutionActorTests.CaptureAsync(platform.Client);
        using (var scope = platform.Host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var bound = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(platformActor, Ct);
            Assert.True(bound.IsSuccess, bound.Error.Code);
            using (services.GetRequiredService<IExecutionActorScope>().Enter(bound.Value))
            {
                var catalog = services.GetRequiredService<AssistantToolCatalog>();

                var orgs = await ExecuteProjectionAsync(catalog, "platform_organizations", new { page = 1, pageSize = 20 });
                Assert.Contains("Gamma S.A.", orgs.Raw, StringComparison.Ordinal);
                Assert.Contains("createdAtUtc", orgs.Raw, StringComparison.Ordinal);
                AssertNoSensitiveLeak(orgs.Raw, secretPhone, "none");

                var orgDetail = await ExecuteProjectionAsync(catalog, "platform_organization", new { organizationId = tenantId });
                Assert.Equal("Gamma S.A.", orgDetail.Json.GetProperty("name").GetString());
                Assert.Contains(owner.UserId, orgDetail.Data.SubjectUserIds);
                AssertNoSensitiveLeak(orgDetail.Raw, secretPhone, "none");

                var accounts = await ExecuteProjectionAsync(catalog, "platform_accounts", new { search = "Dueño Plataforma A5", page = 1, pageSize = 20 });
                Assert.Contains("Dueño Plataforma A5", accounts.Raw, StringComparison.Ordinal);
                Assert.Contains(owner.UserId, accounts.Data.SubjectUserIds);
                AssertNoSensitiveLeak(accounts.Raw, secretPhone, "none");

                var accountDetail = await ExecuteProjectionAsync(catalog, "platform_account", new { accountId = owner.UserId });
                Assert.Equal("Dueño Plataforma A5", accountDetail.Json.GetProperty("displayName").GetString());
                Assert.Contains(owner.UserId, accountDetail.Data.SubjectUserIds);
                AssertNoSensitiveLeak(accountDetail.Raw, secretPhone, "none");
            }
        }

        // Personal: my_organizations incluye memberStatus y my_account nunca filtra el teléfono real.
        await using var personal = await AssistantTurnTestSession.CreateAsync("consumer");
        personal.Provider.Release();
        await AddVerifiedPhoneAsync(personal.Host.Services, personal.Account.UserId, secretPhone);
        await OrganizationJourney.StageAsync(personal.Host, personal.Account, "Org Personal A5", Ct);

        var personalActor = await AssistantExecutionActorTests.CaptureAsync(personal.Client);
        using (var scope = personal.Host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var bound = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(personalActor, Ct);
            Assert.True(bound.IsSuccess, bound.Error.Code);
            using (services.GetRequiredService<IExecutionActorScope>().Enter(bound.Value))
            {
                var catalog = services.GetRequiredService<AssistantToolCatalog>();

                var myAccount = await ExecuteProjectionAsync(catalog, "my_account", new { });
                AssertNoSensitiveLeak(myAccount.Raw, secretPhone, "none");

                var myOrgs = await ExecuteProjectionAsync(catalog, "my_organizations", new { });
                Assert.Contains("Org Personal A5", myOrgs.Raw, StringComparison.Ordinal);
                Assert.Contains("\"memberStatus\":", myOrgs.Raw, StringComparison.Ordinal);
            }
        }
    }

    private static readonly JsonSerializerOptions ReadableJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static async Task<(AssistantCapabilityProjectionToolData Data, JsonElement Json, string Raw)> ExecuteProjectionAsync(
        AssistantToolCatalog catalog, string key, object args)
    {
        var tool = catalog.All.Single(item => item.Key == key);
        var result = await tool.ExecuteAsync(JsonSerializer.SerializeToElement(args), Ct);
        Assert.True(result.IsSuccess, $"{key} falló con {result.Error.Code}");
        var data = Assert.IsType<AssistantCapabilityProjectionToolData>(result.Value);
        var raw = JsonSerializer.Serialize(data.Data, ReadableJson);
        using var parsed = JsonDocument.Parse(raw);
        var json = parsed.RootElement.Clone();
        Assert.True(json.TryGetProperty("partial", out var partial) && !partial.GetBoolean(),
            $"La proyección de {key} debe incluir partial: false.");
        return (data, json, raw);
    }

    private static void AssertNoSensitiveLeak(string raw, string phone, string taxDigits)
    {
        Assert.DoesNotContain(phone, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(phone[^4..], raw, StringComparison.Ordinal);
        if (taxDigits != "none")
        {
            Assert.DoesNotContain(taxDigits, raw, StringComparison.Ordinal);
            Assert.DoesNotContain("71122334", raw, StringComparison.Ordinal);
        }
    }

    private static async Task<AssistantConversationSummaryResponse> CreateConversationAsync(HttpClient client, string path)
    {
        using var response = await AccountJourney.PostAsync(client, path + "/conversations", new { }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
    }

    private static async Task SaveConversationAsync(HttpClient client, string path, AssistantConversationSummaryResponse conversation)
    {
        var current = await client.GetFromJsonAsync<AssistantConversationResponse>(
            path + $"/conversations/{conversation.Id:D}", AssistantTurnTestSession.Json, Ct);
        Assert.NotNull(current);
        using var response = await client.PutAsJsonAsync(path + $"/conversations/{conversation.Id:D}",
            new { isSaved = true, version = current.Conversation.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<(string Event, string Data)> SendMessageAsync(HttpClient client, string path,
        AssistantConversationSummaryResponse conversation, string text)
    {
        var body = JsonSerializer.Serialize(new
        {
            text,
            attachmentIds = Array.Empty<Guid>(),
            conversationVersion = conversation.Version,
        });
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
            path + $"/conversations/{conversation.Id:D}/messages", body, Guid.NewGuid());
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        var terminal = await stream.TerminalAsync(Ct);
        return (terminal.Event, terminal.Data.GetRawText());
    }

    private static async Task<Guid> InviteUserAsync(HttpClient client, string email)
    {
        using var response = await AccountJourney.PostAsync(client, "/api/users/invitations",
            new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return json.GetProperty("invitationId").GetGuid();
    }

    private static async Task<Guid> CreateCompanyWithTaxIdAsync(HttpClient client, string name, string taxIdNumber)
    {
        using var response = await AccountJourney.PostAsync(client, "/api/companies",
            new { name, taxIdNumber, timeZoneId = "America/Argentina/Buenos_Aires" }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private static async Task<Guid> CreateRoleAsync(IServiceProvider rootServices, Guid tenantId, string name,
        RoleScope scope, Guid? companyId, string[] permissions)
    {
        using var diScope = rootServices.CreateScope();
        var services = diScope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var role = Role.Create(name, null, scope, companyId, permissions).Value;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(role);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return role.Id;
    }

    private static async Task InviteExpiredAsync(IServiceProvider rootServices, HttpClient client, Guid tenantId, string email)
    {
        var invitationId = await InviteUserAsync(client, email);
        using var scope = rootServices.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var past = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-2);
        await services.GetRequiredService<ApplicationDbContext>().Invitations
            .Where(row => row.Id == invitationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.ExpiresAtUtc, past), Ct);
    }

    private static async Task<AccountJourney> RegisterWithNameAsync(WebApplicationFactory<Program> host,
        HttpClient client, string displayName)
    {
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<ApplicationDbContext>().Users
            .Where(user => user.Id == account.UserId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.DisplayName, displayName), Ct);
        return account;
    }

    private static async Task<(Guid UserId, Guid MemberId, string Email)> RegisterAndAddMemberAsync(WebApplicationFactory<Program> host,
        Guid tenantId, string displayName, Guid roleId)
    {
        using var client = AssistantTurnTestSession.NewClient(host);
        var account = await RegisterWithNameAsync(host, client, displayName);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(host, tenantId, account.UserId, Ct);
        using var diScope = host.Services.CreateScope();
        var services = diScope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(
                RoleAssignment.Assign(memberId, roleId, RoleScope.Organization, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (account.UserId, memberId, account.Email.Value);
    }

    private static async Task AddVerifiedPhoneAsync(IServiceProvider rootServices, Guid userId, string phone)
    {
        using var scope = rootServices.CreateScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
            Assert.True(method.Verify(now).IsSuccess);
            db.LoginMethods.Add(method);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }
}
