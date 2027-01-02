using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// W2: cada persona permite el Asistente para sus teléfonos desde la app, en Empresa o en Personal, y lo corta ella o quien
/// administra usuarios. Las carreras corren contra PostgreSQL con sesiones reales.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAssistantConsentTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string[] Use = [Permissions.Assistant.Use];

    private WebApplicationFactory<Program> Host(bool enabled = true) => WhatsAppAttentionJourney.Host(factory, new FakeGraph(),
        settings: enabled ? WhatsAppEmployeeJourney.Settings : null).WithFakeCloud();

    [Fact]
    public async Task An_invited_employee_allows_each_phone_and_only_they_or_a_user_manager_can_cut_it()
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync(Use);
        var bruno = await journey.EmployeeAsync(Use);

        var initial = await WhatsAppEmployeeJourney.StateAsync(ana.Client);
        Assert.True(initial.GetProperty("enabled").GetBoolean());
        var phone = Assert.Single(initial.GetProperty("phones").EnumerateArray());
        Assert.Equal(ana.Phone[^4..], phone.GetProperty("ending").GetString());
        Assert.False(phone.GetProperty("requiresPersonal").GetBoolean());
        Assert.Equal(JsonValueKind.Null, phone.GetProperty("allowedAtUtc").ValueKind);
        Assert.DoesNotContain(ana.Phone, initial.GetRawText(), StringComparison.Ordinal);

        // Un aviso que no es el vigente no permite nada, y el teléfono de otra persona no existe para quien pregunta.
        using (var stale = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant",
            new { phoneId = ana.PhoneId, allowed = true, noticeVersion = "anterior" }, Ct)) Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        using (var foreign = await WhatsAppEmployeeJourney.AllowAsync(ana, phoneId: bruno.PhoneId)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Null(await AllowedAsync(ana));

        using (var allowed = await WhatsAppEmployeeJourney.AllowAsync(ana)) Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var first = await AllowedAsync(ana);
        Assert.NotNull(first);
        using (var again = await WhatsAppEmployeeJourney.AllowAsync(ana)) Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(first, await AllowedAsync(ana));
        Assert.Null(await AllowedAsync(bruno));
        await journey.InTenantAsync(async db =>
            Assert.Equal(1, await db.Set<AssistantNoticeAcceptance>().CountAsync(row => row.OwnerUserId == ana.UserId, Ct)));

        var member = $"/api/organization/whatsapp/members/{ana.MemberId}/assistant";
        using (var denied = await bruno.Client.DeleteAsync(member, Ct)) Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(ana.Phone[^4..], Assert.Single((await WhatsAppEmployeeJourney.StateAsync(journey.Owner, member))
            .GetProperty("phones").EnumerateArray()).GetProperty("ending").GetString());
        using (var cut = await journey.Owner.DeleteAsync(member, Ct)) Assert.Equal(HttpStatusCode.NoContent, cut.StatusCode);
        Assert.Null(await AllowedAsync(ana));
        Assert.Empty((await WhatsAppEmployeeJourney.StateAsync(journey.Owner, member)).GetProperty("phones").EnumerateArray());
        using (var unknown = await journey.Owner.DeleteAsync($"/api/organization/whatsapp/members/{Guid.NewGuid()}/assistant", Ct))
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Nothing_is_offered_until_the_organization_and_this_version_enable_it_but_a_cut_always_works()
    {
        await using (var off = Host(enabled: false))
        {
            var hidden = await WhatsAppEmployeeJourney.StartAsync(factory, off);
            var early = await hidden.EmployeeAsync(Use);
            Assert.False((await WhatsAppEmployeeJourney.StateAsync(early.Client)).GetProperty("enabled").GetBoolean());
            Assert.False((await WhatsAppEmployeeJourney.StateAsync(hidden.Owner, "/api/organization/assistant/settings"))
                .GetProperty("employeeWhatsAppAvailable").GetBoolean());
        }

        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        Assert.True((await WhatsAppEmployeeJourney.StateAsync(journey.Owner, "/api/organization/assistant/settings"))
            .GetProperty("employeeWhatsAppAvailable").GetBoolean());
        var without = await journey.EmployeeAsync([Permissions.Users.Read]);
        Assert.False((await WhatsAppEmployeeJourney.StateAsync(without.Client)).GetProperty("enabled").GetBoolean());

        var ana = await journey.EmployeeAsync(Use);
        var notice = (await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("noticeVersion").GetString();
        using (var allowed = await WhatsAppEmployeeJourney.AllowAsync(ana)) allowed.EnsureSuccessStatusCode();
        await journey.EnableEmployeesAsync(false);
        Assert.False((await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("enabled").GetBoolean());
        using (var denied = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant",
            new { phoneId = ana.PhoneId, allowed = true, noticeVersion = notice }, Ct)) Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var cut = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant", new { phoneId = ana.PhoneId, allowed = false }, Ct))
            Assert.Equal(HttpStatusCode.OK, cut.StatusCode);
        await journey.InTenantAsync(async db => Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(Ct)));
    }

    [Fact]
    public async Task The_personal_space_and_the_organization_share_one_permission_on_the_linked_chat()
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync(Use, personal: true);
        Assert.True(Phone(await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("requiresPersonal").GetBoolean());
        await journey.ReceiveAsync(ana, "¿Qué invitaciones se vencieron?");
        Guid link = default;
        await journey.InTenantAsync(async db => link = (await db.Set<WhatsAppConversationLink>().SingleAsync(row => row.AccountId == ana.UserId, Ct)).Id);

        var path = $"/api/me/whatsapp/conversations/{link}/assistant";
        await AccountJourney.AuthorizeAsync(ana.Client, "consumer", Ct);
        var unlinked = await WhatsAppEmployeeJourney.StateAsync(ana.Client, path);
        Assert.True(unlinked.GetProperty("enabled").GetBoolean());
        Assert.False(unlinked.GetProperty("linked").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, unlinked.GetProperty("pendingQuestionAtUtc").ValueKind);
        var body = new { allowed = true, noticeVersion = unlinked.GetProperty("noticeVersion").GetString() };
        using (var early = await ana.Client.PutAsJsonAsync(path, body, Ct)) Assert.Equal(HttpStatusCode.NotFound, early.StatusCode);
        await journey.InTenantAsync(async db => (await db.Set<WhatsAppConversationLink>().SingleAsync(row => row.Id == link, Ct)).Link("Ana", factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
        using (var allowed = await ana.Client.PutAsJsonAsync(path, body, Ct)) Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        using var other = WhatsAppAttentionJourney.Client(host);
        await AccountJourney.RegisterAsync(host, other, Ct);
        using (var foreign = await other.GetAsync(path, Ct)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using (var foreign = await other.PutAsJsonAsync(path, new { allowed = false }, Ct)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        await AccountJourney.AuthorizeAsync(ana.Client, "business", Ct, journey.Tenant);
        Assert.NotNull(await AllowedAsync(ana));
        await journey.InTenantAsync(async db => Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(Ct)));
        using (var cut = await WhatsAppEmployeeJourney.AllowAsync(ana, allowed: false)) cut.EnsureSuccessStatusCode();
        await AccountJourney.AuthorizeAsync(ana.Client, "consumer", Ct);
        Assert.Equal(JsonValueKind.Null, (await WhatsAppEmployeeJourney.StateAsync(ana.Client, path)).GetProperty("allowedAtUtc").ValueKind);
    }

    [Theory]
    [InlineData("organization")]
    [InlineData("permission")]
    [InlineData("module")]
    public async Task When_it_is_no_longer_offered_the_owner_still_sees_and_cuts_what_they_allowed_and_nothing_else(string missing)
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync([]);
        var use = await journey.GrantAsync(ana.MemberId, Permissions.Assistant.Use);
        var second = await journey.AddPhoneAsync(ana.UserId, WhatsAppAttentionJourney.NewPhone());
        using (var allowed = await WhatsAppEmployeeJourney.AllowAsync(ana)) allowed.EnsureSuccessStatusCode();
        var notice = (await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("noticeVersion").GetString();
        switch (missing)
        {
            case "organization": await journey.EnableEmployeesAsync(false); break;
            case "permission":
                await journey.InTenantAsync(async db => db.Remove(await db.Set<RoleAssignment>().SingleAsync(row => row.Id == use, Ct)));
                break;
            default: await WhatsAppAttentionJourney.DisableAsync(host, journey.Tenant, AssistantFeature.Key, Ct); break;
        }

        var state = await WhatsAppEmployeeJourney.StateAsync(ana.Client);
        Assert.False(state.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, state.GetProperty("noticeVersion").ValueKind);
        var phone = Phone(state);
        Assert.Equal(ana.PhoneId, phone.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, phone.GetProperty("pendingQuestionAtUtc").ValueKind);
        using (var denied = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant", new { phoneId = second, allowed = true, noticeVersion = notice }, Ct))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using (var cut = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant", new { phoneId = ana.PhoneId, allowed = false }, Ct))
            Assert.Equal(HttpStatusCode.OK, cut.StatusCode);
        Assert.Empty((await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("phones").EnumerateArray());
        await journey.InTenantAsync(async db => Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(row => row.UserId == ana.UserId, Ct)));
    }

    [Fact]
    public async Task What_was_allowed_in_one_organization_is_neither_seen_nor_cut_from_another()
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync(Use);
        using (var allowed = await WhatsAppEmployeeJourney.AllowAsync(ana)) allowed.EnsureSuccessStatusCode();
        await journey.EnableEmployeesAsync(false);
        var other = await WhatsAppEmployeeJourney.StartAsync(factory, host, enable: false);
        await OrganizationJourney.AddActiveMemberAsync(factory, other.Tenant, ana.UserId, Ct);
        await AccountJourney.AuthorizeAsync(ana.Client, "business", Ct, other.Tenant);
        Assert.Empty((await WhatsAppEmployeeJourney.StateAsync(ana.Client)).GetProperty("phones").EnumerateArray());
        using (var cut = await ana.Client.PutAsJsonAsync("/api/me/whatsapp/assistant", new { phoneId = ana.PhoneId, allowed = false }, Ct)) { }
        await AccountJourney.AuthorizeAsync(ana.Client, "business", Ct, journey.Tenant);
        Assert.NotNull(await AllowedAsync(ana));
    }

    [Fact]
    public async Task Cutting_from_personal_cuts_every_number_of_the_organization_for_that_phone()
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync(Use, personal: true);
        await journey.ReceiveAsync(ana, "Hola");
        var second = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(journey.Owner, second, Ct)) connected.EnsureSuccessStatusCode();
        await (journey with { Number = second }).ReceiveAsync(ana, "Hola");
        var links = Array.Empty<Guid>();
        await journey.InTenantAsync(async db =>
        {
            var rows = await db.Set<WhatsAppConversationLink>().Where(row => row.AccountId == ana.UserId).ToListAsync(Ct);
            foreach (var row in rows) row.Link("Ana", factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            links = [.. rows.Select(row => row.Id)];
        });
        Assert.Equal(2, links.Length);
        using (var allowed = await WhatsAppEmployeeJourney.AllowAsync(ana)) Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(2, await AllowedLinksAsync());

        await AccountJourney.AuthorizeAsync(ana.Client, "consumer", Ct);
        using (var cut = await ana.Client.PutAsJsonAsync($"/api/me/whatsapp/conversations/{links[0]}/assistant", new { allowed = false }, Ct))
            Assert.Equal(HttpStatusCode.OK, cut.StatusCode);
        Assert.Equal(0, await AllowedLinksAsync());

        async Task<int> AllowedLinksAsync()
        {
            var count = 0;
            await journey.InTenantAsync(async db => count = await db.Set<WhatsAppConversationLink>()
                .CountAsync(row => links.Contains(row.Id) && row.AssistantAllowedAtUtc != null, Ct));
            return count;
        }
    }

    [Fact]
    public async Task Concurrent_decisions_leave_one_grant_per_phone_and_none_after_leaving()
    {
        await using var host = Host();
        var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
        var ana = await journey.EmployeeAsync(Use);
        var second = await journey.AddPhoneAsync(ana.UserId, WhatsAppAttentionJourney.NewPhone());
        var results = await Task.WhenAll(WhatsAppEmployeeJourney.AllowAsync(ana), WhatsAppEmployeeJourney.AllowAsync(ana),
            WhatsAppEmployeeJourney.AllowAsync(ana, phoneId: second), WhatsAppEmployeeJourney.AllowAsync(ana, phoneId: second));
        foreach (var response in results) using (response) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await journey.InTenantAsync(async db =>
        {
            Assert.Equal(new[] { ana.PhoneId, second }.Order(), (await db.Set<WhatsAppMemberAssistantAccess>().Select(row => row.PhoneId).ToArrayAsync(Ct)).Order());
            Assert.Equal(1, await db.Set<AssistantNoticeAcceptance>().CountAsync(row => row.OwnerUserId == ana.UserId, Ct));
        });

        for (var round = 0; round < 3; round++)
        {
            var leaving = await journey.EmployeeAsync(Use);
            var notice = (await WhatsAppEmployeeJourney.StateAsync(leaving.Client)).GetProperty("noticeVersion").GetString();
            var allow = leaving.Client.PutAsJsonAsync("/api/me/whatsapp/assistant", new { phoneId = leaving.PhoneId, allowed = true, noticeVersion = notice }, Ct);
            var remove = RemoveAsync(journey, leaving);
            await Task.WhenAll(allow, remove);
            (await allow).Dispose();
            Assert.True((await remove).IsSuccessStatusCode, await (await remove).Content.ReadAsStringAsync(Ct));
            await journey.InTenantAsync(async db =>
            {
                Assert.Equal(MemberStatus.Removed, (await db.Members.SingleAsync(row => row.Id == leaving.MemberId, Ct)).Status);
                Assert.False(await db.Set<WhatsAppMemberAssistantAccess>().AnyAsync(row => row.UserId == leaving.UserId, Ct));
            });
        }
    }

    private static async Task<HttpResponseMessage> RemoveAsync(WhatsAppEmployeeJourney journey, WhatsAppEmployeeJourney.Employee employee)
    {
        var detail = await WhatsAppEmployeeJourney.StateAsync(journey.Owner, $"/api/users/{employee.MemberId}");
        return await journey.Owner.DeleteAsync($"/api/users/{employee.MemberId}?version={detail.GetProperty("version").GetUInt32()}", Ct);
    }

    private static JsonElement Phone(JsonElement state) => Assert.Single(state.GetProperty("phones").EnumerateArray());

    private static async Task<DateTime?> AllowedAsync(WhatsAppEmployeeJourney.Employee employee) =>
        Phone(await WhatsAppEmployeeJourney.StateAsync(employee.Client)).GetProperty("allowedAtUtc") is { ValueKind: JsonValueKind.String } value
            ? value.GetDateTime() : null;
}
