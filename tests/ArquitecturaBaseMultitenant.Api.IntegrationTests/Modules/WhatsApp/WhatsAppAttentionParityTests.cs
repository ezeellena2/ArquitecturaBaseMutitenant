using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-61 + KAN-64: pruebas espejo de conversaciones y equipos en Organización y Plataforma (tomar bajo lock, enviar,
/// notas internas, transferir a equipo o persona/operador exigiendo permiso de atención y borrar equipo), transferencia con más
/// de 100 equipos sin truncamiento, y que crear un equipo o pasar un chat espera la baja o el cambio de permisos en curso de
/// quien elige (el lock de la persona en la organización, el global de operadores en Plataforma) y decide con lo que quedó.
/// </summary>
public sealed class WhatsAppAttentionParityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Conversations_and_teams_behave_identically_in_organization_and_platform(bool platform)
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform, Ct);
        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "Necesito atención");

        var list = await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct));
        var chat = Row(list, senderPhone);
        var chatId = Id(chat);

        // El primero toma; el segundo recibe TakenByOther y su mensaje no sale al Outbox.
        using (var taken = await env.Primary.PostAsync($"{env.ConversationsBase}/conversations/{chatId}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, taken.StatusCode);

        var outboxBefore = await OutboxCountAsync(env.Host);
        using (var secondTake = await env.SecondaryAttendant.PostAsync($"{env.ConversationsBase}/conversations/{chatId}/take", null, Ct))
            Assert.Equal((HttpStatusCode.Conflict, WhatsAppErrors.ConversationTakenByOtherCode),
                (secondTake.StatusCode, await CodeAsync(secondTake)));
        using (var blockedSend = await WhatsAppAttentionJourney.PostAsync(env.SecondaryAttendant,
            $"{env.ConversationsBase}/conversations/{chatId}/messages", new { text = "Intento pisar" }, Ct))
        {
            Assert.Equal((HttpStatusCode.Conflict, WhatsAppErrors.ConversationTakenByOtherCode),
                (blockedSend.StatusCode, await CodeAsync(blockedSend)));
            Assert.Equal(JsonValueKind.String, (await WhatsAppAttentionJourney.JsonAsync(blockedSend, Ct)).GetProperty("takenBy").ValueKind);
        }
        Assert.Equal(outboxBefore, await OutboxCountAsync(env.Host));

        // Quien la tomó responde (sale a Outbox) y deja nota interna (no sale a Outbox).
        using (var sent = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/messages", new { text = "Hola, te atiendo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal(outboxBefore + 1, await OutboxCountAsync(env.Host));

        using (var note = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/notes", new { text = "Nota interna espejo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, note.StatusCode);
        Assert.Equal(outboxBefore + 1, await OutboxCountAsync(env.Host));

        // Alta y edición de equipo; transferir al equipo deja el chat sin tomar en ese equipo.
        var teamBody = platform
            ? (object)new { name = "Soporte espejo", memberIds = new[] { env.SecondaryAttendantTargetId } }
            : new { name = "Soporte espejo", inbox = "Customers", memberIds = new[] { env.SecondaryAttendantTargetId } };
        using var createdTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase, teamBody, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTeam.StatusCode);
        var team = await JsonAsync(createdTeam);
        var teamId = Id(team);

        using var updatedTeam = await env.Primary.PutAsJsonAsync($"{env.TeamsBase}/{teamId}", new
        {
            name = "Soporte espejo editado",
            memberIds = new[] { env.SecondaryAttendantTargetId },
            notifyAfterMinutes = 15,
            version = team.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, updatedTeam.StatusCode);
        var updatedTeamVersion = (await JsonAsync(updatedTeam)).GetProperty("version").GetUInt32();

        var versionBeforeTeamTransfer = await ConversationVersionAsync(env.Primary, env.ConversationsBase, chatId);
        using (var toTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/transfer", new { teamId, version = versionBeforeTeamTransfer }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, toTeam.StatusCode);
            var transferredRow = await JsonAsync(toTeam);
            Assert.Equal(teamId, transferredRow.GetProperty("team").GetProperty("id").GetGuid());
            Assert.Equal(JsonValueKind.Null, transferredRow.GetProperty("assignee").ValueKind);
        }

        // Transferir a alguien sin permiso de atender (incluyendo operador de Plataforma con solo Manage) da 400 en memberId.
        var versionAfterTeamTransfer = await ConversationVersionAsync(env.Primary, env.ConversationsBase, chatId);
        using (var rejectedNoAttend = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { memberId = env.NonAttendantTargetId, version = versionAfterTeamTransfer }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejectedNoAttend.StatusCode);
            Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejectedNoAttend, Ct)).GetProperty("errors").TryGetProperty("memberId", out _));
        }

        // Transferir a quien sí tiene permiso de atender lo deja tomado por esa persona/operador.
        using (var toPerson = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { memberId = env.SecondaryAttendantTargetId, version = versionAfterTeamTransfer }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, toPerson.StatusCode);
            var assignedRow = await JsonAsync(toPerson);
            Assert.Equal(env.SecondaryAttendantTargetId, assignedRow.GetProperty("assignee").GetProperty("id").GetGuid());
        }

        // Borrar el equipo deja el chat sin equipo.
        using (var deleted = await env.Primary.DeleteAsync($"{env.TeamsBase}/{teamId}?version={updatedTeamVersion}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var afterDelete = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, afterDelete.GetProperty("team").ValueKind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transfer_people_for_an_unteamed_conversation_include_members_beyond_one_hundred_teams(bool platform)
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform, Ct);
        await env.SeedOverOneHundredTeamsWithLastMemberAsync(105, Ct);

        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "Consulta sin equipo");
        var list = await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct));
        var chatId = Id(Row(list, senderPhone));

        var people = await JsonAsync(await env.Primary.GetAsync(
            $"{env.ConversationsBase}/conversations/{chatId}/transfer-options/people?pageSize=50", Ct));
        var ids = people.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray();

        Assert.Contains(env.SecondaryAttendantTargetId, ids);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pass_to_lists_only_active_accounts_that_can_attend_and_a_suspended_account_is_rejected(bool platform)
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform, Ct);
        var (suspendedTargetId, suspendedUserId) = await env.AddAttendantAsync(factory, Ct);
        // Un equipo con quien atiende, quien no tiene el permiso de la bandeja y quien después queda suspendido en toda la plataforma.
        Guid[] members = [env.SecondaryAttendantTargetId, env.NonAttendantTargetId, suspendedTargetId];
        var name = "Pasar a " + Guid.NewGuid().ToString("N")[..6];
        var teamBody = platform ? (object)new { name, memberIds = members } : new { name, inbox = "Customers", memberIds = members };
        using var createdTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase, teamBody, Ct);
        Assert.Equal(HttpStatusCode.Created, createdTeam.StatusCode);
        var teamId = Id(await JsonAsync(createdTeam));
        await SuspendAsync(env, suspendedUserId);

        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "¿Quién me atiende?");
        var chatId = Id(Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), senderPhone));
        using (var toTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary, $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { teamId, version = await ConversationVersionAsync(env.Primary, env.ConversationsBase, chatId) }, Ct))
            Assert.Equal(HttpStatusCode.OK, toTeam.StatusCode);

        // «Pasar a» ofrece solo a quien el pase acepta (KAN-86).
        var people = (await JsonAsync(await env.Primary.GetAsync(
            $"{env.ConversationsBase}/conversations/{chatId}/transfer-options/people?pageSize=50", Ct)))
            .GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal([env.SecondaryAttendantTargetId], people);

        // Elegir igual a la cuenta suspendida (una pantalla vieja) es el 400 de siempre en memberId, y el chat no cambia.
        using (var rejected = await WhatsAppAttentionJourney.PostAsync(env.Primary, $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { memberId = suspendedTargetId, version = await ConversationVersionAsync(env.Primary, env.ConversationsBase, chatId) }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejected, Ct)).GetProperty("errors").TryGetProperty("memberId", out _));
        }
        var after = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("assignee").ValueKind);
    }

    /// <summary>Suspende la cuenta en toda la plataforma, como Plataforma, sin tocar su membresía ni sus roles.</summary>
    private async Task SuspendAsync(ScopeEnvironment env, Guid userId)
    {
        await using (var owner = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await owner.OpenAsync(Ct);
            await using var suspend = new NpgsqlCommand("""
                UPDATE identity."AspNetUsers" SET "Status" = 'Suspended' WHERE "Id" = @user_id
                """, owner);
            suspend.Parameters.AddWithValue("user_id", userId);
            Assert.Equal(1, await suspend.ExecuteNonQueryAsync(Ct));
        }
        await CacheGenerations.AdvanceAsync(env.Host.Services, Ct, CacheTags.Account(userId));
    }

    [Fact]
    public async Task Platform_transfer_waits_for_an_operator_permission_change_in_progress_and_rejects_when_attend_is_removed()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: true, Ct);
        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "Consulta concurrente");
        var chat = Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), senderPhone);
        var chatId = Id(chat);

        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, Ct);
        await using var change = await connection.BeginTransactionAsync(Ct);
        await SqlAsync(connection, change, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            ("key", AdvisoryLockKeys.PlatformOperators));
        await SqlAsync(connection, change, """
            UPDATE platform."PlatformPermissionAssignments"
            SET "Permissions" = ARRAY[@permission]::text[]
            WHERE "UserId" = @userId
            """, ("permission", PlatformPermissions.WhatsApp.Manage), ("userId", env.SecondaryAttendantTargetId));

        var transfer = WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { memberId = env.SecondaryAttendantTargetId, version = chat.GetProperty("version").GetUInt32() }, Ct);

        await WaitForAdvisoryWaiterAsync(AdvisoryLockKeys.PlatformOperators);
        Assert.False(transfer.IsCompleted);
        await change.CommitAsync(Ct);

        using var rejected = await transfer;
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejected, Ct)).GetProperty("errors").TryGetProperty("memberId", out _));
        var after = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("assignee").ValueKind);
    }

    [Fact]
    public async Task Organization_team_create_waits_for_a_member_removal_in_progress_and_rejects_the_member()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: false, Ct);
        var tenant = env.TenantId!.Value;
        var key = AdvisoryLockKeys.For(tenant, "whatsapp-assignee", env.SecondaryAttendantUserId);
        var name = "Equipo en baja " + Guid.NewGuid().ToString("N")[..6];

        // Otra transacción tiene el lock de la persona y la da de baja, todavía sin confirmar.
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenant, Ct);
        await using var removal = await connection.BeginTransactionAsync(Ct);
        await SqlAsync(connection, removal, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", ("key", key));
        await SqlAsync(connection, removal, """UPDATE tenant."Members" SET "Status" = 'Removed', "PeriodId" = NULL WHERE "Id" = @member""",
            ("member", env.SecondaryAttendantTargetId));

        var created = WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase,
            new { name, inbox = "Customers", memberIds = new[] { env.SecondaryAttendantTargetId } }, Ct);
        await WaitForAdvisoryWaiterAsync(key);
        Assert.False(created.IsCompleted);
        await removal.CommitAsync(Ct);

        using var rejected = await created;
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejected, Ct)).GetProperty("errors").TryGetProperty("memberIds", out _));
        Assert.False(await TeamExistsAsync(env, name));
    }

    [Fact]
    public async Task Platform_team_create_waits_for_an_operator_removal_in_progress_and_rejects_the_operator()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: true, Ct);
        var name = "Mesa en baja " + Guid.NewGuid().ToString("N")[..6];

        // Otra transacción tiene el lock de operadores y lo quita como operador, como Quitar acceso, todavía sin confirmar.
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, Ct);
        await using var removal = await connection.BeginTransactionAsync(Ct);
        await SqlAsync(connection, removal, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            ("key", AdvisoryLockKeys.PlatformOperators));
        await SqlAsync(connection, removal, """DELETE FROM platform."PlatformPermissionAssignments" WHERE "UserId" = @userId""",
            ("userId", env.SecondaryAttendantTargetId));
        await SqlAsync(connection, removal, """UPDATE identity."AspNetUsers" SET "IsPlatformOperator" = false WHERE "Id" = @userId""",
            ("userId", env.SecondaryAttendantTargetId));

        var created = WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase,
            new { name, memberIds = new[] { env.SecondaryAttendantTargetId } }, Ct);
        await WaitForAdvisoryWaiterAsync(AdvisoryLockKeys.PlatformOperators);
        Assert.False(created.IsCompleted);
        await removal.CommitAsync(Ct);

        using var rejected = await created;
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejected, Ct)).GetProperty("errors").TryGetProperty("memberIds", out _));
        Assert.False(await TeamExistsAsync(env, name));
    }

    [Fact]
    public async Task Organization_transfer_waits_for_a_member_removal_in_progress_and_leaves_the_conversation_untaken()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: false, Ct);
        var tenant = env.TenantId!.Value;
        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "Consulta para pasar");
        var chat = Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), senderPhone);
        var chatId = Id(chat);
        // La persona usó la bandeja: sus permisos quedan en la caché, que la baja recién invalida al confirmar.
        using (var warm = await env.SecondaryAttendant.GetAsync($"{env.ConversationsBase}/conversations", Ct))
            Assert.Equal(HttpStatusCode.OK, warm.StatusCode);

        var key = AdvisoryLockKeys.For(tenant, "whatsapp-assignee", env.SecondaryAttendantUserId);
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenant, Ct);
        await using var removal = await connection.BeginTransactionAsync(Ct);
        await SqlAsync(connection, removal, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", ("key", key));
        await SqlAsync(connection, removal, """UPDATE tenant."Members" SET "Status" = 'Removed', "PeriodId" = NULL WHERE "Id" = @member""",
            ("member", env.SecondaryAttendantTargetId));

        var transfer = WhatsAppAttentionJourney.PostAsync(env.Primary, $"{env.ConversationsBase}/conversations/{chatId}/transfer",
            new { memberId = env.SecondaryAttendantTargetId, version = chat.GetProperty("version").GetUInt32() }, Ct);
        await WaitForAdvisoryWaiterAsync(key);
        Assert.False(transfer.IsCompleted);
        await removal.CommitAsync(Ct);

        using var rejected = await transfer;
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.True((await WhatsAppAttentionJourney.JsonAsync(rejected, Ct)).GetProperty("errors").TryGetProperty("memberId", out _));
        var after = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("assignee").ValueKind);
    }

    /// <summary>
    /// KAN-286: la baja de una cuenta suelta sus chats tomados bajo el mismo lock de la persona que «Pasar». Un «Pasar» a esa
    /// persona que ya pasó su control y todavía no confirmó hace esperar a la baja, que después lee el chat ya asignado y lo
    /// suelta: ningún chat queda tomado por la cuenta borrada.
    /// </summary>
    [Fact]
    public async Task Account_deletion_waits_for_a_transfer_in_progress_to_that_person_and_releases_the_chat()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: false, Ct);
        var tenant = env.TenantId!.Value;
        var senderPhone = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(senderPhone, "Consulta durante la baja");
        var chatId = Id(Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), senderPhone));

        // El «Pasar» en curso: tiene el lock de la persona y ya le asignó el chat, sin confirmar todavía.
        var key = AdvisoryLockKeys.For(tenant, "whatsapp-assignee", env.SecondaryAttendantUserId);
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenant, Ct);
        await using var transfer = await connection.BeginTransactionAsync(Ct);
        await SqlAsync(connection, transfer, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", ("key", key));
        await SqlAsync(connection, transfer, """
            UPDATE tenant."WhatsAppChats" SET "AssigneeUserId" = @user, "TakenAtUtc" = now() WHERE "Id" = @chat
            """, ("user", env.SecondaryAttendantUserId), ("chat", chatId));

        var deletion = AccountDeletionStepAsync(env.Host, env.SecondaryAttendantUserId, tenant);
        await WaitForAdvisoryWaiterAsync(key);
        Assert.False(deletion.IsCompleted);
        await transfer.CommitAsync(Ct);
        await deletion;

        var after = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, after.GetProperty("assignee").ValueKind);
    }

    /// <summary>El paso de WhatsApp de la baja en una organización, en su alcance y su UoW, como lo corre el trabajo de bajas.</summary>
    private static async Task AccountDeletionStepAsync(WebApplicationFactory<Program> host, Guid userId, Guid tenantId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var participant = services.GetServices<IAccountDeletionParticipant>()
            .Single(value => value.GetType().Name == "WhatsAppAccountDeletionParticipant");
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var done = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await participant.ExecuteAsync(new AccountDeletionContext(userId, nowUtc, tenantId, TenantKind.Business), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(done.IsSuccess);
    }

    /// <summary>
    /// KAN-61: un equipo de Plataforma admite solo operadores activos, como la organización admite solo miembros activos. Lo
    /// que se muestra y lo que se valida es lo mismo: quien deja de estar activo sale de la ficha del equipo, y el equipo se
    /// guarda con lo que muestra la pantalla sin tener que sacarlo a mano.
    /// </summary>
    [Fact]
    public async Task Platform_teams_accept_only_active_operators_and_hide_the_ones_that_stop_being_active()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: true, Ct);
        using var manager = WhatsAppAttentionJourney.Client(env.Host);
        var managerAccount = await AccountJourney.RegisterAsync(env.Host, manager, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, managerAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        // 1. Operador invitado pendiente (aún no aceptó).
        using var invitedResp = await PlatformJourney.PostAsync(manager, "/api/platform/operators/invitations",
            new { email = $"pendiente-{Guid.NewGuid():N}@example.test", permissions = new[] { PlatformPermissions.WhatsApp.Attend } }, Ct);
        Assert.Equal(HttpStatusCode.Created, invitedResp.StatusCode);
        var invitedId = Id(await JsonAsync(invitedResp));

        // 2. Un operador que integra un equipo y después lo suspenden.
        using var suspendedClient = WhatsAppAttentionJourney.Client(env.Host);
        var suspendedAccount = await AccountJourney.RegisterAsync(env.Host, suspendedClient, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, suspendedAccount.UserId, [PlatformPermissions.WhatsApp.Attend], Ct);
        var members = new[] { env.SecondaryAttendantTargetId, suspendedAccount.UserId };
        using var validTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase,
            new { name = "Mesa válida " + Guid.NewGuid().ToString("N")[..6], memberIds = members }, Ct);
        Assert.Equal(HttpStatusCode.Created, validTeam.StatusCode);
        var teamId = Id(await JsonAsync(validTeam));
        using (var suspended = await PlatformJourney.PostAsync(manager, $"/api/platform/accounts/{suspendedAccount.UserId:D}/suspend",
            new { reason = "Suspendido para prueba" }, Ct))
            Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);

        // 3. Operador con baja programada.
        using var deletionClient = WhatsAppAttentionJourney.Client(env.Host);
        var deletionAccount = await AccountJourney.RegisterAsync(env.Host, deletionClient, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, deletionAccount.UserId, [PlatformPermissions.WhatsApp.Attend], Ct);
        using (var deletion = await PlatformJourney.PostAsync(manager, $"/api/platform/accounts/{deletionAccount.UserId:D}/deletion",
            new { reason = "Baja legal" }, Ct))
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);

        // La ficha ya no muestra al suspendido, y el equipo se guarda con lo que muestra, como lo manda la pantalla.
        var detail = await JsonAsync(await env.Primary.GetAsync($"{env.TeamsBase}/{teamId}", Ct));
        Guid[] shown = [.. detail.GetProperty("members").EnumerateArray().Select(Id)];
        Assert.Equal(new[] { env.SecondaryAttendantTargetId }, shown);
        var detailVersion = detail.GetProperty("version").GetUInt32();
        using var renamed = await env.Primary.PutAsJsonAsync($"{env.TeamsBase}/{teamId}",
            new { name = "Mesa renombrada " + Guid.NewGuid().ToString("N")[..6], memberIds = shown, version = detailVersion }, Ct);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var teamVersion = (await JsonAsync(await env.Primary.GetAsync($"{env.TeamsBase}/{teamId}", Ct))).GetProperty("version").GetUInt32();

        foreach (var invalidOperatorId in new[] { invitedId, suspendedAccount.UserId, deletionAccount.UserId })
        {
            using var createRejected = await WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase,
                new { name = "Mesa inválida " + Guid.NewGuid().ToString("N")[..6], memberIds = new[] { invalidOperatorId } }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, createRejected.StatusCode);
            Assert.True((await WhatsAppAttentionJourney.JsonAsync(createRejected, Ct)).GetProperty("errors").TryGetProperty("memberIds", out _));

            using var updateRejected = await env.Primary.PutAsJsonAsync($"{env.TeamsBase}/{teamId}",
                new { name = "Mesa editada", memberIds = new[] { invalidOperatorId }, version = teamVersion }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, updateRejected.StatusCode);
            Assert.True((await WhatsAppAttentionJourney.JsonAsync(updateRejected, Ct)).GetProperty("errors").TryGetProperty("memberIds", out _));
        }
    }

    [Fact]
    public async Task Removing_attend_permission_or_removing_operator_releases_taken_platform_chats_keeping_team()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: true, Ct);
        using var manager = WhatsAppAttentionJourney.Client(env.Host);
        var managerAccount = await AccountJourney.RegisterAsync(env.Host, manager, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, managerAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        using var teamResp = await WhatsAppAttentionJourney.PostAsync(env.Primary, env.TeamsBase,
            new { name = "Mesa soporte " + Guid.NewGuid().ToString("N")[..6], memberIds = new[] { env.SecondaryAttendantTargetId } }, Ct);
        Assert.Equal(HttpStatusCode.Created, teamResp.StatusCode);
        var teamId = Id(await JsonAsync(teamResp));

        // 1. Quitar platform.whatsapp.attend libera la consulta tomada conservando el equipo.
        var sender1 = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(sender1, "Consulta uno");
        var chat1 = Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), sender1);
        var chat1Id = Id(chat1);
        using (var toTeam = await WhatsAppAttentionJourney.PostAsync(env.Primary,
            $"{env.ConversationsBase}/conversations/{chat1Id}/transfer",
            new { teamId, version = chat1.GetProperty("version").GetUInt32() }, Ct))
            Assert.Equal(HttpStatusCode.OK, toTeam.StatusCode);
        using (var take1 = await env.SecondaryAttendant.PostAsync($"{env.ConversationsBase}/conversations/{chat1Id}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, take1.StatusCode);
        using (var reply1 = await WhatsAppAttentionJourney.PostAsync(env.SecondaryAttendant,
            $"{env.ConversationsBase}/conversations/{chat1Id}/messages", new { text = "Te respondo" }, Ct))
            Assert.Equal(HttpStatusCode.Created, reply1.StatusCode);

        var op1Version = (await JsonAsync(await manager.GetAsync($"/api/platform/accounts/{env.SecondaryAttendantTargetId:D}", Ct)))
            .GetProperty("operatorVersion").GetUInt32();
        using (var change = await SendWithKeyAsync(manager, HttpMethod.Put,
            $"/api/platform/accounts/{env.SecondaryAttendantTargetId:D}/operator",
            new { version = op1Version, reason = "Ya no atiende consultas", permissions = new[] { PlatformPermissions.WhatsApp.Manage } }))
            Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        var released1 = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chat1Id}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, released1.GetProperty("assignee").ValueKind);
        Assert.Equal(teamId, released1.GetProperty("team").GetProperty("id").GetGuid());

        await env.ReceiveAsync(sender1, "Sigo esperando");
        Assert.NotNull(await PlatformWaitingSinceAsync(env.Host, chat1Id));
        using (var retake1 = await env.Primary.PostAsync($"{env.ConversationsBase}/conversations/{chat1Id}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, retake1.StatusCode);

        // 2. Dar de baja al operador también libera sus consultas tomadas.
        using var op2Client = WhatsAppAttentionJourney.Client(env.Host);
        var op2Account = await AccountJourney.RegisterAsync(env.Host, op2Client, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, op2Account.UserId, [PlatformPermissions.WhatsApp.Attend], Ct);
        await AccountJourney.AuthorizeAsync(op2Client, "platform", Ct);

        var sender2 = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(sender2, "Consulta dos");
        var chat2Id = Id(Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), sender2));
        using (var take2 = await op2Client.PostAsync($"{env.ConversationsBase}/conversations/{chat2Id}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, take2.StatusCode);

        var op2Version = (await JsonAsync(await manager.GetAsync($"/api/platform/accounts/{op2Account.UserId:D}", Ct)))
            .GetProperty("operatorVersion").GetUInt32();
        using (var removed = await SendWithKeyAsync(manager, HttpMethod.Delete,
            $"/api/platform/accounts/{op2Account.UserId:D}/operator",
            new { version = op2Version, reason = "Fin de acceso operador" }))
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

        var released2 = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chat2Id}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, released2.GetProperty("assignee").ValueKind);
        Assert.NotNull(await PlatformWaitingSinceAsync(env.Host, chat2Id));
        using (var retake2 = await env.Primary.PostAsync($"{env.ConversationsBase}/conversations/{chat2Id}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, retake2.StatusCode);
    }

    [Fact]
    public async Task Suspending_a_platform_operator_releases_taken_platform_chats()
    {
        await using var env = await ScopeEnvironment.StartAsync(factory, platform: true, Ct);
        using var manager = WhatsAppAttentionJourney.Client(env.Host);
        var managerAccount = await AccountJourney.RegisterAsync(env.Host, manager, Ct);
        await PlatformOperators.GrantAsync(env.Host.Services, managerAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        var sender = WhatsAppAttentionJourney.NewPhone();
        await env.ReceiveAsync(sender, "Consulta de operador suspendido");
        var chatId = Id(Row(await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations", Ct)), sender));
        using (var take = await env.SecondaryAttendant.PostAsync($"{env.ConversationsBase}/conversations/{chatId}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, take.StatusCode);
        using (var reply = await WhatsAppAttentionJourney.PostAsync(env.SecondaryAttendant,
            $"{env.ConversationsBase}/conversations/{chatId}/messages", new { text = "Respondida" }, Ct))
            Assert.Equal(HttpStatusCode.Created, reply.StatusCode);

        using (var suspended = await PlatformJourney.PostAsync(manager,
            $"/api/platform/accounts/{env.SecondaryAttendantTargetId:D}/suspend",
            new { reason = "Suspensión temporal" }, Ct))
            Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);

        var released = (await JsonAsync(await env.Primary.GetAsync($"{env.ConversationsBase}/conversations/{chatId}", Ct)))
            .GetProperty("conversation");
        Assert.Equal(JsonValueKind.Null, released.GetProperty("assignee").ValueKind);

        await env.ReceiveAsync(sender, "Nuevo mensaje tras suspender");
        Assert.NotNull(await PlatformWaitingSinceAsync(env.Host, chatId));
        using (var retake = await env.Primary.PostAsync($"{env.ConversationsBase}/conversations/{chatId}/take", null, Ct))
            Assert.Equal(HttpStatusCode.OK, retake.StatusCode);
    }

    private static async Task<DateTime?> PlatformWaitingSinceAsync(WebApplicationFactory<Program> host, Guid chatId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformWhatsAppChat>()
            .AsNoTracking().SingleAsync(chat => chat.Id == chatId, Ct)).WaitingSinceUtc;
    }

    private static Task<HttpResponseMessage> SendWithKeyAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static async Task<bool> TeamExistsAsync(ScopeEnvironment env, string name) =>
        (await JsonAsync(await env.Primary.GetAsync($"{env.TeamsBase}?search={Uri.EscapeDataString(name)}", Ct)))
            .GetProperty("items").EnumerateArray().Any(team => team.GetProperty("name").GetString() == name);

    private async Task WaitForAdvisoryWaiterAsync(string key)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0))
            """, connection);
        command.Parameters.AddWithValue("key", key);
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if ((bool)(await command.ExecuteScalarAsync(Ct))!) return;
            await Task.Delay(50, Ct);
        }
        Assert.Fail("El pedido no esperó el lock de la persona o de los operadores.");
    }

    private static async Task SqlAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<uint> ConversationVersionAsync(HttpClient client, string basePath, Guid id) =>
        (await JsonAsync(await client.GetAsync($"{basePath}/conversations/{id}", Ct)))
            .GetProperty("conversation").GetProperty("version").GetUInt32();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using (response) return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await WhatsAppAttentionJourney.JsonAsync(response, Ct)).GetProperty("code").GetString();

    private static JsonElement Row(JsonElement list, string waId) =>
        list.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("displayNumber").GetString() == waId);

    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    private static async Task<int> OutboxCountAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages
            .CountAsync(value => value.Channel == "whatsapp", Ct);
    }

    private sealed class ScopeEnvironment(WebApplicationFactory<Program> host, HttpClient primary, HttpClient secondaryAttendant,
        HttpClient anonymous, bool platform, Guid? tenantId, Guid primaryUserId, string phoneNumberId, string conversationsBase,
        string teamsBase, Guid secondaryAttendantTargetId, Guid secondaryAttendantUserId, Guid nonAttendantTargetId) : IAsyncDisposable
    {
        public WebApplicationFactory<Program> Host => host;
        public HttpClient Primary => primary;
        public HttpClient SecondaryAttendant => secondaryAttendant;
        public Guid? TenantId => tenantId;
        public string ConversationsBase => conversationsBase;
        public string TeamsBase => teamsBase;
        /// <summary>El id que se elige al pasar o al armar un equipo: el miembro en la organización, la cuenta en Plataforma.</summary>
        public Guid SecondaryAttendantTargetId => secondaryAttendantTargetId;
        /// <summary>Su cuenta, la de la clave del lock de la persona.</summary>
        public Guid SecondaryAttendantUserId => secondaryAttendantUserId;
        public Guid NonAttendantTargetId => nonAttendantTargetId;

        public static async Task<ScopeEnvironment> StartAsync(ApiFactory factory, bool platform, CancellationToken ct)
        {
            var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
            if (platform)
            {
                var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
                {
                    ["WhatsApp:PhoneNumberId"] = phoneNumberId,
                    ["WhatsApp:AccessToken"] = "configured-token",
                    ["WhatsApp:BusinessAccountId"] = "waba-platform-" + phoneNumberId,
                });
                var primary = WhatsAppAttentionJourney.Client(host);
                var primaryAccount = await AccountJourney.RegisterAsync(host, primary, ct);
                await PlatformOperators.GrantAsync(host.Services, primaryAccount.UserId,
                    [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], ct);
                await AccountJourney.AuthorizeAsync(primary, "platform", ct);

                var number = (await WhatsAppAttentionJourney.JsonAsync(await primary.GetAsync("/api/platform/whatsapp/number", ct), ct))
                    .GetProperty("number");
                using (var on = await primary.PutAsJsonAsync("/api/platform/whatsapp/number",
                    new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, ct))
                    Assert.Equal(HttpStatusCode.OK, on.StatusCode);

                var secondary = WhatsAppAttentionJourney.Client(host);
                var secondaryAccount = await AccountJourney.RegisterAsync(host, secondary, ct);
                await PlatformOperators.GrantAsync(host.Services, secondaryAccount.UserId, [PlatformPermissions.WhatsApp.Attend], ct);
                await AccountJourney.AuthorizeAsync(secondary, "platform", ct);

                using var manageOnlyClient = WhatsAppAttentionJourney.Client(host);
                var manageOnlyAccount = await AccountJourney.RegisterAsync(host, manageOnlyClient, ct);
                await PlatformOperators.GrantAsync(host.Services, manageOnlyAccount.UserId, [PlatformPermissions.WhatsApp.Manage], ct);

                return new ScopeEnvironment(host, primary, secondary, WhatsAppAttentionJourney.Client(host), true, null,
                    primaryAccount.UserId, phoneNumberId, "/api/platform/whatsapp", "/api/platform/whatsapp/teams",
                    secondaryAccount.UserId, secondaryAccount.UserId, manageOnlyAccount.UserId);
            }
            else
            {
                var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
                var primary = WhatsAppAttentionJourney.Client(host);
                var (owner, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, primary, ct);
                using (var connected = await WhatsAppAttentionJourney.ConnectAsync(primary, phoneNumberId, ct))
                    Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

                var (secondary, secondaryMemberId, secondaryUserId) =
                    await MemberWithPermissionsAsync(factory, host, tenant, ct, Permissions.WhatsApp.Customers);
                var (nonAttendantClient, nonAttendantMemberId, _) =
                    await MemberWithPermissionsAsync(factory, host, tenant, ct, Permissions.WhatsApp.Manage);
                nonAttendantClient.Dispose();

                return new ScopeEnvironment(host, primary, secondary, WhatsAppAttentionJourney.Client(host), false, tenant,
                    owner.UserId, phoneNumberId, "/api/organization/whatsapp/customers", "/api/organization/whatsapp/teams",
                    secondaryMemberId, secondaryUserId, nonAttendantMemberId);
            }
        }

        public Task ReceiveAsync(string from, string text) =>
            WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, from, text, Ct);

        /// <summary>Otra persona que puede atender: el id que se elige y su cuenta.</summary>
        public async Task<(Guid TargetId, Guid UserId)> AddAttendantAsync(ApiFactory factory, CancellationToken ct)
        {
            if (!platform)
            {
                var (client, memberId, userId) = await MemberWithPermissionsAsync(factory, host, tenantId!.Value, ct, Permissions.WhatsApp.Customers);
                client.Dispose();
                return (memberId, userId);
            }
            using var operatorClient = WhatsAppAttentionJourney.Client(host);
            var account = await AccountJourney.RegisterAsync(host, operatorClient, ct);
            await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.WhatsApp.Attend], ct);
            return (account.UserId, account.UserId);
        }

        public async Task SeedOverOneHundredTeamsWithLastMemberAsync(int count, CancellationToken ct)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            if (!platform)
                services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId!.Value, TenantKind.Business);

            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                for (var index = 1; index < count; index++)
                {
                    var name = string.Create(CultureInfo.InvariantCulture, $"Equipo {index:D3} {Guid.NewGuid().ToString("N")[..6]}");
                    if (platform) db.Set<PlatformWhatsAppTeam>().Add(PlatformWhatsAppTeam.Create(name, null, []));
                    else db.Set<WhatsAppTeam>().Add(WhatsAppTeam.Create(name, WhatsAppInbox.Customers, null, []));
                }

                var lastName = "Zeta " + Guid.NewGuid().ToString("N")[..8];
                if (platform)
                {
                    db.Set<PlatformWhatsAppTeam>().Add(PlatformWhatsAppTeam.Create(lastName, null, [secondaryAttendantTargetId]));
                    services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(
                        AuditActorKind.PlatformOperator, primaryUserId, "WhatsApp platform teams fixture",
                        services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                }
                else
                {
                    db.Set<WhatsAppTeam>().Add(WhatsAppTeam.Create(lastName, WhatsAppInbox.Customers, null, [secondaryAttendantTargetId]));
                }

                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }

        public async ValueTask DisposeAsync()
        {
            anonymous.Dispose();
            secondaryAttendant.Dispose();
            primary.Dispose();
            await host.DisposeAsync();
        }

        private static async Task<(HttpClient Client, Guid MemberId, Guid UserId)> MemberWithPermissionsAsync(ApiFactory factory,
            WebApplicationFactory<Program> host, Guid tenant, CancellationToken ct, params string[] permissions)
        {
            var client = WhatsAppAttentionJourney.Client(host);
            var account = await AccountJourney.RegisterAsync(host, client, ct);
            var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenant, account.UserId, ct);
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..6], null, RoleScope.Organization, null, permissions).Value;
            using (var setup = factory.Services.CreateScope())
            {
                var services = setup.ServiceProvider;
                services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    services.GetRequiredService<ApplicationDbContext>()
                        .AddRange(role, RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, ct);
            }
            await AccountJourney.AuthorizeAsync(client, "business", ct, tenant);
            return (client, memberId, account.UserId);
        }
    }
}
