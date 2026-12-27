using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El aviso es solo para quien hoy puede atender la bandeja: se mira al armarlo y otra vez con el correo ya en la cola, justo antes de
/// que salga. Devolverle el permiso a alguien despierta el que esperaba.
/// </summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_employee_without_the_permission_gets_no_notice_until_it_comes_back(bool withAnotherRole)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var employee = await EmployeeAsync(world, desk);
        var alone = await desk.TeamAsync(10, Ct, employee.MemberId);
        var shared = await desk.TeamAsync(10, Ct, employee.MemberId, await world.MemberIdAsync(desk.TenantId, desk.Account.UserId, Ct));
        await SaveRoleAsync(desk, employee.RoleId, Permissions.Audit.Read);
        await desk.WaitAsync(alone, minutesAgo: 15, Ct);
        await desk.WaitAsync(shared, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);

        // El Dueño, que sí atiende, recibe el del equipo compartido. En el otro nadie puede atender: queda sin marcar.
        Assert.Empty(await EmailsAsync(world.Host, employee.Email));
        Assert.Equal($"Tenés 1 chat esperando en {shared.Name}", Assert.Single(await desk.EmailsAsync(Ct)).Subject);
        Assert.True(await desk.IsMarkedAsync(shared, Ct));
        Assert.False(await desk.IsMarkedAsync(alone, Ct));

        if (withAnotherRole) await GiveRoleAsync(desk, employee.MemberId, Permissions.WhatsApp.Customers);
        else await SaveRoleAsync(desk, employee.RoleId, Permissions.WhatsApp.Customers);
        await world.DeliverAsync(Ct);
        Assert.Equal($"Tenés 1 chat esperando en {alone.Name}", Assert.Single(await EmailsAsync(world.Host, employee.Email)).Subject);
        Assert.True(await desk.IsMarkedAsync(alone, Ct));
        Assert.Single(await desk.EmailsAsync(Ct));
    }

    /// <summary>
    /// Lo que todavía no vence conserva su señal: sumarle un permiso a un rol solo hace mirar lo vencido, así editar roles no junta señales.
    /// </summary>
    [Fact]
    public async Task Editing_a_role_does_not_schedule_again_what_is_not_due_yet()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var employee = await EmployeeAsync(world, desk);
        await desk.WaitAsync(await desk.TeamAsync(30, Ct, employee.MemberId), minutesAgo: 3, Ct);
        await world.DeliverAsync(Ct);
        var scheduled = Assert.Single(world.Pending);

        await SaveRoleAsync(desk, employee.RoleId, Permissions.WhatsApp.Customers, Permissions.Audit.Read);
        await world.DeliverAsync(Ct);
        await SaveRoleAsync(desk, employee.RoleId, Permissions.WhatsApp.Customers);

        Assert.Equal(scheduled, Assert.Single(world.Pending));
    }

    [Fact]
    public async Task An_operator_gets_the_notice_only_while_the_platform_lets_them_attend()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        var desk = await world.PlatformAsync(Ct);
        using var client = WhatsAppAttentionJourney.Client(world.Host);
        var leaving = await AccountJourney.RegisterAsync(world.Host, client, Ct);
        await PlatformOperators.GrantAsync(world.Host.Services, leaving.UserId, [PlatformPermissions.WhatsApp.Attend], Ct);
        var alone = await desk.TeamAsync(10, Ct, leaving.UserId);
        var shared = await desk.TeamAsync(10, Ct, leaving.UserId, desk.Account.UserId);
        using var op = await OperatorAsync(world);

        await ChangeOperatorAsync(op, leaving.UserId, PlatformPermissions.Audit.Read);
        var chat = await desk.WaitAsync(alone, minutesAgo: 15, Ct);
        await desk.WaitAsync(shared, minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.Empty(await EmailsAsync(world.Host, leaving.Email.Value));
        Assert.Single(await desk.EmailsAsync(Ct));
        Assert.False(await desk.IsMarkedAsync(alone, Ct));

        await ChangeOperatorAsync(op, leaving.UserId, PlatformPermissions.WhatsApp.Attend);
        await world.DeliverAsync(Ct);
        Assert.Contains(alone.Name, Assert.Single(await EmailsAsync(world.Host, leaving.Email.Value)).Subject, StringComparison.Ordinal);
        Assert.True((await SendQueuedAsync(world, leaving.Email.Value)).IsAccepted);

        // Deja de ser operador: no sale el que estaba en la cola ni le llega el del período siguiente.
        await ChangeOperatorAsync(op, leaving.UserId);
        AssertRevoked(await SendQueuedAsync(world, leaving.Email.Value));
        await desk.TakeAsync(chat, Ct);
        await desk.WaitAsync(alone, minutesAgo: 14, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await EmailsAsync(world.Host, leaving.Email.Value));
        Assert.False(await desk.IsMarkedAsync(alone, Ct));
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("organization")]
    [InlineData("module")]
    [InlineData("permission")]
    public async Task A_queued_notice_goes_out_only_if_it_still_applies(string change)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var employee = await EmployeeAsync(world, desk);
        await desk.WaitAsync(await desk.TeamAsync(10, Ct, employee.MemberId), minutesAgo: 15, Ct);
        await world.DeliverAsync(Ct);
        Assert.Single(await EmailsAsync(world.Host, employee.Email));

        if (change == "organization") await ChangeOrganizationAsync(world.Host, desk.TenantId, organization => organization.Suspend());
        else if (change == "module") await ChangeModuleAsync(world, desk, WhatsAppFeature.Key, enabled: false);
        else if (change == "permission") await SaveRoleAsync(desk, employee.RoleId, Permissions.WhatsApp.Internal);

        var receipt = await SendQueuedAsync(world, employee.Email);
        if (change == "nothing") Assert.True(receipt.IsAccepted, receipt.SafeCode);
        else AssertRevoked(receipt);
    }

    /// <summary>La clave del correo dice la bandeja: atender Clientes no alcanza para el aviso de Internos ni para el de Plataforma.</summary>
    [Fact]
    public async Task Each_inbox_asks_for_its_own_permission_before_sending()
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var employee = await EmployeeAsync(world, desk);
        Assert.Equal((true, false, false), await AllowedAsync());

        await SaveRoleAsync(desk, employee.RoleId, Permissions.WhatsApp.Internal);
        Assert.Equal((false, true, false), await AllowedAsync());

        async Task<(bool Customers, bool Internal, bool Platform)> AllowedAsync() =>
            (await AllowsAsync("whatsapp.waiting.customers", desk.TenantId), await AllowsAsync("whatsapp.waiting.internal", desk.TenantId),
                await AllowsAsync("whatsapp.waiting.platform", null));

        async Task<bool> AllowsAsync(string key, Guid? organizationId)
        {
            await using var scope = world.Host.Services.CreateAsyncScope();
            var policy = Assert.Single(scope.ServiceProvider.GetServices<IEmailDispatchPolicy>(), item => item.Key == key);
            // Con la organización de otra bandeja, o sin ella, no sale.
            Assert.False(await policy.AllowsAsync(Guid.CreateVersion7(), organizationId is null ? desk.TenantId : null, employee.Email, Ct));
            return await policy.AllowsAsync(Guid.CreateVersion7(), organizationId, employee.Email, Ct);
        }
    }

    private static void AssertRevoked(OutboxDeliveryReceipt receipt)
    {
        Assert.False(receipt.IsAccepted);
        Assert.False(receipt.IsRetryable);
        Assert.Equal(OutboxMessage.RevokedCode, receipt.SafeCode);
    }

    private sealed record Employee(string Email, Guid MemberId, Guid RoleId);

    /// <summary>Alguien de la organización con un rol propio que atiende la bandeja de Clientes.</summary>
    private async Task<Employee> EmployeeAsync(WaitingNoticeWorld world, WaitingNoticeWorld.Desk desk)
    {
        using var client = WhatsAppAttentionJourney.Client(world.Host);
        var account = await AccountJourney.RegisterAsync(world.Host, client, Ct);
        await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, desk.TenantId, account.UserId, Permissions.WhatsApp.Customers);
        var memberId = await world.MemberIdAsync(desk.TenantId, account.UserId, Ct);
        return new Employee(account.Email.Value, memberId, await desk.ReadAsync(db => db.RoleAssignments.AsNoTracking()
            .Where(assignment => assignment.MemberId == memberId).Select(assignment => assignment.RoleId).SingleAsync(Ct)));
    }

    /// <summary>El Dueño edita el rol y le deja solo esos permisos.</summary>
    private static async Task SaveRoleAsync(WaitingNoticeWorld.Desk desk, Guid roleId, params string[] permissions)
    {
        var role = await desk.Client.GetFromJsonAsync<JsonElement>($"/api/roles/{roleId}", Ct);
        using var saved = await desk.Client.PutAsJsonAsync($"/api/roles/{roleId}", new
        {
            name = role.GetProperty("name").GetString(),
            description = (string?)null,
            scope = "Organization",
            companyId = (Guid?)null,
            permissions,
            version = role.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>El Dueño crea otro rol con esos permisos y se lo da en lugar del que tenía.</summary>
    private static async Task GiveRoleAsync(WaitingNoticeWorld.Desk desk, Guid memberId, params string[] permissions)
    {
        using var created = await WhatsAppAttentionJourney.PostAsync(desk.Client, "/api/roles",
            new { name = "Atención " + Guid.NewGuid().ToString("N")[..6], description = (string?)null, scope = "Organization", companyId = (Guid?)null, permissions }, Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var roleId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetGuid();
        var version = (await desk.Client.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct)).GetProperty("version").GetUInt32();
        using var saved = await desk.Client.PutAsJsonAsync($"/api/users/{memberId}",
            new { roleIds = new[] { roleId }, companies = Array.Empty<object>(), version }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Otro operador le deja solo esos permisos o, sin ninguno, le quita el acceso a Plataforma.</summary>
    private static async Task ChangeOperatorAsync(HttpClient op, Guid accountId, params string[] permissions)
    {
        var version = (await op.GetFromJsonAsync<JsonElement>($"/api/platform/accounts/{accountId}", Ct)).GetProperty("operatorVersion").GetUInt32();
        const string reason = "Prueba del aviso de espera";
        using var request = new HttpRequestMessage(permissions.Length == 0 ? HttpMethod.Delete : HttpMethod.Put,
            $"/api/platform/accounts/{accountId}/operator")
        {
            Content = permissions.Length == 0 ? JsonContent.Create(new { version, reason }) : JsonContent.Create(new { version, reason, permissions }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var changed = await op.SendAsync(request, Ct);
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Manda por el canal, como lo hace la cola, el único aviso encolado para esa dirección.</summary>
    private static async Task<OutboxDeliveryReceipt> SendQueuedAsync(WaitingNoticeWorld world, string address)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var protector = services.GetRequiredService<IPayloadProtector>();
        var rows = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(row => row.Channel == OutboxChannel.Email).ToArrayAsync(Ct);
        var (id, tenantId, payload) = Assert.Single(rows.Select(row => (row.Id, row.TenantId, Payload: Read(row.EncryptedPayload))),
            row => row.Payload is not null && JsonSerializer.Deserialize<EmailMessage>(row.Payload) is { } message
                && message.To == address && message.Subject.Contains("esperando", StringComparison.Ordinal));
        var sender = services.GetServices<IChannelSender>().OfType<IChannelReceiptSender>().Single(item => item.Key == OutboxChannel.Email);
        return await sender.SendWithReceiptAsync(payload!, tenantId, id, Ct);

        // La base es compartida: lo que cifró otro host no se puede leer y no es de esta prueba.
        string? Read(string encrypted)
        {
            try { return protector.Unprotect(encrypted); }
            catch (System.Security.Cryptography.CryptographicException) { return null; }
        }
    }
}
