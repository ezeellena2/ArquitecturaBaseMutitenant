using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Cancelar o purgar una invitación no es una baja: la charla que nombraba a esa persona sigue, guardada o no, y solo la exportación deja de
/// nombrarla. Borrar la cuenta sí la esconde, también a quien todavía no había aceptado. Y Auditoría y el uso del Asistente contestan
/// después de cualquiera de las dos. Son turnos completos, con el motor, los permisos y la base reales: la herramienta sola no lo muestra.
/// </summary>
public sealed class AssistantEndedInvitationTests(AssistantEndedInvitationTests.Stage stage) : IClassFixture<AssistantEndedInvitationTests.Stage>
{
    private const string DeletedMarker = "[Cuenta borrada]";
    private const string InvitedMarker = "[Persona invitada]";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private AssistantTurnTestSession Session => stage.Session;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_closed_invitation_keeps_the_chat_going_and_only_the_export_stops_naming_it(bool purged, bool saved)
    {
        var email = NewEmail();
        var invited = await stage.InviteAsync(email, expired: purged);
        var chat = await ChatAboutInvitationsAsync(email, purged ? "Expired" : "Pending", saved);

        if (purged) await stage.PurgeExpiredAsync();
        else await stage.CancelAsAnotherPersonAsync(invited.InvitationId);

        Assert.Equal((MemberStatus.Removed, null), await stage.MemberAsync(invited.MemberId));
        // La misma charla sigue: Auditoría nombra lo que pasó con la invitación y no corta la respuesta.
        var masked = PersonalDataMask.Email(email.Value);
        await AnsweredAsync(chat, "org_audit", reply: $"Se cerró la invitación de {masked}.");
        Assert.Contains(masked, LastToolResult(), StringComparison.Ordinal);
        await AnsweredAsync(chat);

        var history = await Session.HistoryAsync(chat.Id, Ct);
        Assert.False(history!.Conversation.HasDeletedAccount);
        Assert.Contains(history.Messages.Items, message => message.Text.Contains(email.Value, StringComparison.Ordinal));
        var listed = Assert.Single(await ListAsync(saved), row => row.GetProperty("id").GetGuid() == chat.Id);
        Assert.False(listed.GetProperty("hasDeletedAccount").GetBoolean());

        var export = await ExportAsync(chat, "es-AR");
        Assert.Contains(InvitedMarker, export, StringComparison.Ordinal);
        Assert.DoesNotContain(email.Value, export, StringComparison.Ordinal);
        Assert.DoesNotContain(masked, export, StringComparison.Ordinal);
        Assert.DoesNotContain(DeletedMarker, export, StringComparison.Ordinal);
        Assert.Contains("[Invited person]", await ExportAsync(chat, "en-US"), StringComparison.Ordinal);
    }

    /// <summary>La cancelan justo mientras el Asistente contesta sobre ella: la respuesta llega entera.</summary>
    [Fact]
    public async Task Cancelling_the_invitation_while_the_answer_is_on_its_way_does_not_cut_it()
    {
        var invited = await stage.InviteAsync(NewEmail());
        var chat = await Session.ConversationAsync();
        Session.Provider.Reached = moment => moment == AssistantTurnTestProvider.Moment.BetweenTexts
            ? OutsideAsync(() => stage.CancelAsAnotherPersonAsync(invited.InvitationId)) : Task.CompletedTask;
        try
        {
            await AnsweredAsync(chat, "org_invitations", new() { ["status"] = "Pending", ["page"] = 1, ["pageSize"] = 20 });
        }
        finally
        {
            Session.Provider.Reached = null;
        }

        Assert.Equal((MemberStatus.Removed, null), await stage.MemberAsync(invited.MemberId));
        Assert.Contains((await Session.HistoryAsync(chat.Id, Ct))!.Messages.Items, message => message.Text == AssistantTurnTestProvider.Answer);

        // Lo hace otra persona: corre fuera del turno, sin su actor ni su decisión de acceso.
        static Task OutsideAsync(Func<Task> change)
        {
            using (ExecutionContext.SuppressFlow()) return Task.Run(change);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleting_the_account_of_a_pending_invitation_hides_the_chat_and_audit_still_answers(bool saved)
    {
        var email = NewEmail();
        var invited = await stage.InviteAsync(email);
        var chat = await ChatAboutInvitationsAsync(email, "Pending", saved);

        // Se registró con ese correo, nunca aceptó la invitación y después borró su cuenta.
        await stage.RegisterAndDeleteAsync(email);

        Assert.Equal((MemberStatus.Removed, MemberRemovalReason.AccountDeleted), await stage.MemberAsync(invited.MemberId));
        using (var blocked = await SendAsync(chat, Session.Client))
            await AssistantTurnTestSession.AssertProblemAsync(blocked, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);
        if (saved)
        {
            Assert.True((await Session.HistoryAsync(chat.Id, Ct))!.Conversation.HasDeletedAccount);
            var export = await ExportAsync(chat, "es-AR");
            Assert.Contains(DeletedMarker, export, StringComparison.Ordinal);
            Assert.DoesNotContain(email.Value, export, StringComparison.Ordinal);
            Assert.DoesNotContain(InvitedMarker, export, StringComparison.Ordinal);
        }
        else
        {
            using var hidden = await Session.Client.GetAsync(Session.Path + $"/conversations/{chat.Id:D}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
            Assert.DoesNotContain(await ListAsync(saved: false), row => row.GetProperty("id").GetGuid() == chat.Id);
        }

        // Auditoría todavía la muestra con su correo a medias. A la IA no le llega, y la charla nueva no queda atada a quien ya se fue.
        var other = await Session.ConversationAsync();
        await AnsweredAsync(other, "org_audit");
        Assert.DoesNotContain(PersonalDataMask.Email(email.Value), LastToolResult(), StringComparison.Ordinal);
        await AnsweredAsync(other);
    }

    [Fact]
    public async Task Audit_and_usage_answer_after_someone_who_worked_here_deleted_the_account()
    {
        const string name = "Rita Baja Quiroga";
        using var client = AssistantTurnTestSession.NewClient(Session.Host);
        var (account, _) = await stage.JoinAsync(client, name, Permissions.Assistant.Use, Permissions.Users.Read, Permissions.Users.Invite);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, Session.Path + "/notice");
        await stage.InviteAsync(NewEmail(), client: client);
        await AskOnceAsync(client);
        var month = await stage.UsageMonthAsync(account.UserId);

        await stage.DeleteAccountAsync(account.UserId);

        var chat = await Session.ConversationAsync();
        await AnsweredAsync(chat, "org_audit");
        Assert.Contains("Cuenta borrada", LastToolResult(), StringComparison.Ordinal);
        Assert.DoesNotContain(name, LastToolResult(), StringComparison.Ordinal);
        await AnsweredAsync(chat, "org_assistant_usage", new() { ["month"] = month, ["groupBy"] = "Person", ["page"] = 1, ["pageSize"] = 20 });
        Assert.Contains("Cuenta no disponible", LastToolResult(), StringComparison.Ordinal);
        Assert.DoesNotContain(name, LastToolResult(), StringComparison.Ordinal);
        await AnsweredAsync(chat);
    }

    /// <summary>La baja que empezó y todavía no terminó: la pantalla la sigue nombrando, y a la IA ya no le llega su nombre.</summary>
    [Fact]
    public async Task Audit_answers_without_the_name_while_an_account_is_being_deleted()
    {
        const string name = "Bruno Saliente Peralta";
        using var client = AssistantTurnTestSession.NewClient(Session.Host);
        var (account, memberId) = await stage.JoinAsync(client, name, Permissions.Users.Invite);
        await stage.InviteAsync(NewEmail(), client: client);
        await stage.SaveAsync((_, db, _) => Task.FromResult(db.Add(AuditEntry.Create(Session.TenantId!.Value, AuditActorKind.System, null,
            AuditAction.Updated, nameof(Member), memberId, """{"Status":{"old":0,"new":1}}""", stage.NowUtc))));
        await stage.StartDeletionAsync(account.UserId);

        var chat = await Session.ConversationAsync();
        await AnsweredAsync(chat, "org_audit");

        Assert.DoesNotContain(name, LastToolResult(), StringComparison.Ordinal);
        await AnsweredAsync(chat);
    }

    [Fact]
    public async Task Audit_answers_with_a_change_of_someone_who_is_no_longer_in_the_database()
    {
        await stage.SaveAsync((_, db, _) =>
        {
            db.AddRange(
                AuditEntry.Create(Session.TenantId!.Value, AuditActorKind.System, null, AuditAction.Updated, nameof(Member), Guid.CreateVersion7(), "{}", stage.NowUtc),
                AuditEntry.Create(Session.TenantId!.Value, AuditActorKind.User, Guid.CreateVersion7(), AuditAction.Updated, nameof(Role), Guid.CreateVersion7(), "{}", stage.NowUtc));
            return Task.CompletedTask;
        });

        var chat = await Session.ConversationAsync();
        await AnsweredAsync(chat, "org_audit");
        await AnsweredAsync(chat);
    }

    // Cada una con su dominio: enmascarado, un correo solo se distingue de otro por ahí.
    private static Email NewEmail() => Email.Create($"invitada@{Guid.NewGuid():N}.example.test").Value;

    private string LastToolResult() => Session.LastToolResult();

    /// <summary>Pregunta qué invitaciones hay y la respuesta nombra a esa persona por su correo.</summary>
    private async Task<AssistantConversationSummaryResponse> ChatAboutInvitationsAsync(Email email, string status, bool saved)
    {
        var chat = await Session.ConversationAsync();
        await AnsweredAsync(chat, "org_invitations", new() { ["status"] = status, ["page"] = 1, ["pageSize"] = 20 }, $"Falta que acepte {email.Value}.");
        Assert.Contains(email.Value, LastToolResult(), StringComparison.Ordinal);
        var current = (await Session.HistoryAsync(chat.Id, Ct))!.Conversation;
        if (!saved) return current;
        using var response = await Session.Client.PutAsJsonAsync(Session.Path + $"/conversations/{chat.Id:D}", new { isSaved = true, version = current.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await Session.HistoryAsync(chat.Id, Ct))!.Conversation;
    }

    private async Task AnsweredAsync(AssistantConversationSummaryResponse chat, string? tool = null, Dictionary<string, object?>? arguments = null, string? reply = null)
    {
        var terminal = await Session.AskAsync(chat.Id, tool, arguments, reply);
        Assert.True(terminal.Event == "done", $"{tool}: {terminal.Data}");
    }

    private async Task<HttpResponseMessage> SendAsync(AssistantConversationSummaryResponse chat, HttpClient client)
    {
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, Session.Path + $"/conversations/{chat.Id:D}/messages",
            AssistantTurnTestSession.Body(chat), Guid.NewGuid());
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);
    }

    /// <summary>Otra persona usa el Asistente: queda su consumo del mes.</summary>
    private async Task AskOnceAsync(HttpClient client)
    {
        Session.Provider.ToolKey = null;
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, Session.Path + "/conversations", "{}", Guid.NewGuid());
        using var created = await client.SendAsync(request, Ct);
        using var response = await SendAsync((await created.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!, client);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("done", (await stream.TerminalAsync(Ct)).Event);
    }

    private async Task<JsonElement[]> ListAsync(bool saved)
    {
        var page = await Session.Client.GetFromJsonAsync<JsonElement>(Session.Path + $"/conversations?saved={(saved ? "true" : "false")}", Ct);
        return [.. page.GetProperty("items").EnumerateArray()];
    }

    private async Task<string> ExportAsync(AssistantConversationSummaryResponse chat, string culture)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Session.Path + $"/conversations/{chat.Id:D}/export?format=markdown");
        request.Headers.AcceptLanguage.ParseAdd(culture);
        using var response = await Session.Client.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadAsStringAsync(Ct);
    }

    /// <summary>Una organización y un host para todos los casos: lo que dejó uno en Auditoría también lo lee el que sigue.</summary>
    public sealed class Stage : IAsyncLifetime
    {
        internal AssistantTurnTestSession Session { get; private set; } = null!;
        private IServiceProvider Services => Session.Host.Services;
        internal DateTime NowUtc => Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        /// <summary>La baja puede terminar en otro mes. Conservá el mes civil del turno antes de que se anonimice la cuenta.</summary>
        internal async Task<string> UsageMonthAsync(Guid userId)
        {
            await using var scope = Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var usageUtc = await services.GetRequiredService<ApplicationDbContext>().Set<AssistantFinancialOperation>()
                .Where(row => row.ScopeTenantId == Session.TenantId && row.UserId == userId && row.State == AssistantFinancialState.Completed)
                .Select(row => row.CreatedAtUtc).SingleAsync(AssistantTurnTestSession.Ct);
            return AssistantTurnTestSession.OrganizationUsageMonth(services.GetRequiredService<ITimeZoneService>(), usageUtc);
        }

        public async ValueTask InitializeAsync()
        {
            Session = await AssistantTurnTestSession.CreateAsync("business");
            Session.Provider.Release();
        }

        internal async Task<(Guid InvitationId, Guid MemberId)> InviteAsync(Email email, bool expired = false, HttpClient? client = null)
        {
            using var issued = await AccountJourney.PostAsync(client ?? Session.Client, "/api/users/invitations",
                new { email = email.Value, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, AssistantTurnTestSession.Ct);
            Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync(AssistantTurnTestSession.Ct));
            var id = (await issued.Content.ReadFromJsonAsync<JsonElement>(AssistantTurnTestSession.Ct)).GetProperty("invitationId").GetGuid();
            var memberId = Guid.Empty;
            await SaveAsync(async (_, db, ct) =>
            {
                var invitation = await db.Invitations.SingleAsync(row => row.Id == id, ct);
                memberId = invitation.MemberId;
                if (!expired) return;
                db.Entry(invitation).Property(row => row.IssuedAtUtc).CurrentValue = NowUtc.AddDays(-67);
                db.Entry(invitation).Property(row => row.ExpiresAtUtc).CurrentValue = NowUtc.AddDays(-60);
            });
            return (id, memberId);
        }

        /// <summary>La cancela otra persona de la organización, no quien preguntó.</summary>
        internal async Task CancelAsAnotherPersonAsync(Guid invitationId)
        {
            using var client = AssistantTurnTestSession.NewClient(Session.Host);
            await JoinAsync(client, "Colega de Usuarios", Permissions.Users.Read, Permissions.Users.Invite);
            using var cancelled = await client.DeleteAsync($"/api/users/invitations/{invitationId:D}", AssistantTurnTestSession.Ct);
            Assert.True(cancelled.StatusCode == HttpStatusCode.NoContent, await cancelled.Content.ReadAsStringAsync(AssistantTurnTestSession.Ct));
        }

        internal async Task PurgeExpiredAsync()
        {
            await DueInvitations.RecordAsync(Services, AssistantTurnTestSession.Ct);
            await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(Services).PurgeAsync([Session.TenantId!.Value], AssistantTurnTestSession.Ct);
        }

        internal async Task<(MemberStatus Status, MemberRemovalReason? Reason)> MemberAsync(Guid memberId)
        {
            (MemberStatus, MemberRemovalReason?) state = default;
            await SaveAsync(async (_, db, ct) =>
            {
                var member = await db.Members.AsNoTracking().SingleAsync(row => row.Id == memberId, ct);
                Assert.Null(member.UserId);
                state = (member.Status, member.RemovalReason);
            });
            return state;
        }

        /// <summary>Alguien activo en la organización, con ese nombre, esos permisos y su sesión abierta.</summary>
        internal async Task<(AccountJourney Account, Guid MemberId)> JoinAsync(HttpClient client, string name, params string[] permissions)
        {
            var account = await AccountJourney.RegisterAsync(Session.Host, client, AssistantTurnTestSession.Ct);
            var memberId = await OrganizationJourney.AddActiveMemberAsync(Session.Host, Session.TenantId!.Value, account.UserId, AssistantTurnTestSession.Ct);
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..12], null, RoleScope.Organization, null, permissions).Value;
            await SaveAsync(async (_, db, ct) =>
            {
                db.AddRange(role, RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
                await db.Users.Where(user => user.Id == account.UserId).ExecuteUpdateAsync(set => set.SetProperty(user => user.DisplayName, name), ct);
            });
            await AccountJourney.AuthorizeAsync(client, "business", AssistantTurnTestSession.Ct, Session.TenantId!.Value);
            return (account, memberId);
        }

        internal async Task RegisterAndDeleteAsync(Email email)
        {
            using var client = AssistantTurnTestSession.NewClient(Session.Host);
            await DeleteAccountAsync((await AccountJourney.RegisterAsync(Session.Host, client, AssistantTurnTestSession.Ct, email)).UserId);
        }

        /// <summary>La baja entera, como la hace la cola al vencer el plazo de gracia.</summary>
        internal async Task DeleteAccountAsync(Guid userId)
        {
            await RequestDeletionAsync(userId);
            await DueDeletions.RunAsync(Services, AssistantTurnTestSession.Ct);
        }

        /// <summary>La baja tomada y todavía sin terminar.</summary>
        internal async Task StartDeletionAsync(Guid userId)
        {
            await RequestDeletionAsync(userId);
            await SaveAsync(async (services, _, ct) => Assert.True(await services.GetRequiredService<IAccountDeletionRepository>()
                .ClaimAsync(userId, Guid.CreateVersion7(), NowUtc, NowUtc.AddMinutes(30), ct)));
        }

        private Task RequestDeletionAsync(Guid userId) => SaveAsync(async (services, _, ct) => Assert.True((await services
            .GetRequiredService<IUserRepository>().RequestDeletionAsync(userId, "Baja de prueba", NowUtc.AddDays(-31), 30, ct)).IsSuccess));

        internal async Task SaveAsync(Func<IServiceProvider, ApplicationDbContext, CancellationToken, Task> change)
        {
            await using var scope = Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(Session.TenantId!.Value);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await change(services, services.GetRequiredService<ApplicationDbContext>(), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTurnTestSession.Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        public ValueTask DisposeAsync() => Session is null ? ValueTask.CompletedTask : Session.DisposeAsync();
    }
}
