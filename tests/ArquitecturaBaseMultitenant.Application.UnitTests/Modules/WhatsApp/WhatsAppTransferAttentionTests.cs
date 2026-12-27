using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppTransferAttentionTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 26, 14, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Passing_an_assistant_chat_to_a_person_switches_to_manual_attention_cancels_the_burst_and_records_who_transferred()
    {
        var luciaId = Guid.CreateVersion7();
        var juanUserId = Guid.CreateVersion7();
        var juanMemberId = Guid.CreateVersion7();
        var chat = OpenAssistantChat();
        var burstMessageId = Guid.CreateVersion7();
        var dueAtUtc = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(burstMessageId, StartUtc.AddMinutes(1), null));
        var nowUtc = StartUtc.AddMinutes(5);
        var modeChanges = new List<WhatsAppChatModeChange>();
        var editor = CreateOrganizationEditor(chat, luciaId, juanMemberId, juanUserId, teamIds: [], nowUtc, modeChanges);

        var result = await editor.TransferAsync(WhatsAppInbox.Customers, chat.Id,
            new TransferWhatsAppConversationRequest(null, juanMemberId, 0), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(juanUserId, chat.AssigneeUserId);
        Assert.Equal(WhatsAppAttentionMode.Person, chat.AttentionMode);
        Assert.Null(chat.TurnDueAtUtc);
        Assert.Null(chat.AssistantBurstMessageId);
        Assert.Null(chat.WaitingSinceUtc);
        Assert.False(WhatsAppAssistantTurnPolicy.IsCurrent(chat, new RunWhatsAppAssistantTurn(Guid.CreateVersion7(), chat.Id, burstMessageId, dueAtUtc)));
        var change = Assert.Single(modeChanges);
        Assert.Equal(WhatsAppAttentionMode.Assistant, change.PreviousMode);
        Assert.Equal(WhatsAppAttentionMode.Person, change.Mode);
        Assert.Equal(WhatsAppChatModeChangeReason.Manual, change.Reason);
        Assert.Equal(luciaId, change.ChangedByUserId);
        Assert.Equal(nowUtc, change.ChangedAtUtc);
    }

    [Fact]
    public async Task Passing_an_assistant_chat_to_a_team_switches_to_manual_attention_starts_waiting_and_preserves_wait_on_next_team_transfer()
    {
        var luciaId = Guid.CreateVersion7();
        var ventasTeamId = Guid.CreateVersion7();
        var soporteTeamId = Guid.CreateVersion7();
        var chat = OpenAssistantChat();
        chat.RecordOutbound(StartUtc.AddMinutes(1), "Te ayudo con eso.");
        var burstMessageId = Guid.CreateVersion7();
        Assert.NotNull(chat.ScheduleAssistantBurst(burstMessageId, StartUtc.AddMinutes(2), null));
        var firstTransferUtc = StartUtc.AddMinutes(5);
        var modeChanges = new List<WhatsAppChatModeChange>();
        var editor = CreateOrganizationEditor(chat, luciaId, Guid.CreateVersion7(), Guid.CreateVersion7(),
            [ventasTeamId, soporteTeamId], firstTransferUtc, modeChanges);

        var first = await editor.TransferAsync(WhatsAppInbox.Customers, chat.Id,
            new TransferWhatsAppConversationRequest(ventasTeamId, null, 0), Ct);

        Assert.True(first.IsSuccess);
        Assert.Equal(ventasTeamId, chat.TeamId);
        Assert.Null(chat.AssigneeUserId);
        Assert.Equal(WhatsAppAttentionMode.Person, chat.AttentionMode);
        Assert.Null(chat.TurnDueAtUtc);
        Assert.Null(chat.AssistantBurstMessageId);
        Assert.Equal(firstTransferUtc, chat.WaitingSinceUtc);
        Assert.Equal(firstTransferUtc, chat.WaitsForPersonSince(assistantAttends: true));
        var change = Assert.Single(modeChanges);
        Assert.Equal(WhatsAppAttentionMode.Assistant, change.PreviousMode);
        Assert.Equal(WhatsAppAttentionMode.Person, change.Mode);
        Assert.Equal(WhatsAppChatModeChangeReason.Manual, change.Reason);
        Assert.Equal(luciaId, change.ChangedByUserId);
        Assert.Equal(firstTransferUtc, change.ChangedAtUtc);

        // Pasarlo a otro equipo cuando ya está en atención manual conserva la espera y no duplica el cambio de modo.
        var secondTransferUtc = StartUtc.AddMinutes(9);
        var secondEditor = CreateOrganizationEditor(chat, luciaId, Guid.CreateVersion7(), Guid.CreateVersion7(),
            [ventasTeamId, soporteTeamId], secondTransferUtc, modeChanges);
        var second = await secondEditor.TransferAsync(WhatsAppInbox.Customers, chat.Id,
            new TransferWhatsAppConversationRequest(soporteTeamId, null, 0), Ct);

        Assert.True(second.IsSuccess);
        Assert.Equal(soporteTeamId, chat.TeamId);
        Assert.Equal(WhatsAppAttentionMode.Person, chat.AttentionMode);
        Assert.Equal(firstTransferUtc, chat.WaitingSinceUtc);
        Assert.Single(modeChanges);
    }

    private static WhatsAppChat OpenAssistantChat()
    {
        var chat = WhatsAppChat.ForCustomer(Guid.CreateVersion7(), PhoneNumber.Create("+5491155550123").Value,
            Guid.CreateVersion7(), StartUtc);
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RecordInbound(StartUtc, "Necesito ayuda");
        return chat;
    }

    private static WhatsAppConversationEditor CreateOrganizationEditor(WhatsAppChat chat, Guid actorUserId,
        Guid targetMemberId, Guid targetUserId, Guid[] teamIds, DateTime nowUtc, List<WhatsAppChatModeChange> modeChanges)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(nowUtc, TimeSpan.Zero));
        var roleId = Guid.CreateVersion7();
        var chats = InterfaceStub.Of<IWhatsAppChatRepository>(new()
        {
            [nameof(IWhatsAppChatRepository.LockAssigneesAsync)] = _ => Task.CompletedTask,
            [nameof(IWhatsAppChatRepository.GetForUpdateAsync)] = _ => Task.FromResult<WhatsAppChat?>(chat),
            [nameof(IWhatsAppChatRepository.Add)] = args =>
            {
                if (args[0] is WhatsAppChatModeChange change) modeChanges.Add(change);
                return null;
            },
        });
        var teams = InterfaceStub.Of<IWhatsAppTeamRepository>(new()
        {
            [nameof(IWhatsAppTeamRepository.LockAsync)] = _ => Task.CompletedTask,
        });
        var teamReader = InterfaceStub.Of<IWhatsAppTeamReader>(new()
        {
            [nameof(IWhatsAppTeamReader.ListActiveMembersAsync)] = _ => Task.FromResult<IReadOnlyList<WhatsAppTeamMemberRow>>(
                [new WhatsAppTeamMemberRow(targetMemberId, targetUserId)]),
            [nameof(IWhatsAppTeamReader.FindOrganizationAsync)] = args =>
            {
                var id = (Guid)args[0]!;
                return Task.FromResult(teamIds.Contains(id)
                    ? new WhatsAppTeamRow(id, "Equipo", WhatsAppInbox.Customers, [], null, 1)
                    : null);
            },
        });
        var teamGuard = new WhatsAppTeamGuard(teams, null!, teamReader);
        var userStatuses = InterfaceStub.Of<IUserStatusReader>(new()
        {
            [nameof(IUserStatusReader.ListActiveAsync)] = args => Task.FromResult((IReadOnlyCollection<Guid>)args[0]!),
        });
        var roleReader = InterfaceStub.Of<IRoleReader>(new()
        {
            [nameof(IRoleReader.ListActiveMembersAsync)] = _ => Task.FromResult<IReadOnlyList<RoleHolderRow>>(
                [new RoleHolderRow(targetUserId, [roleId], new Dictionary<Guid, IReadOnlyList<Guid>>())]),
            [nameof(IRoleReader.ListPermissionsByRoleAsync)] = _ => Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(
                new Dictionary<Guid, IReadOnlyList<string>> { [roleId] = [Permissions.WhatsApp.Customers] }),
        });
        var attendance = new WhatsAppAttendancePolicy(userStatuses, roleReader, null!);
        var liveOutbox = InterfaceStub.Of<ILiveNoticeOutbox>(new()
        {
            [nameof(ILiveNoticeOutbox.Add)] = _ => null,
        });
        var tenant = InterfaceStub.Of<ITenantContext>(new()
        {
            ["get_" + nameof(ITenantContext.TenantId)] = _ => (Guid?)Guid.CreateVersion7(),
        });
        var convReader = InterfaceStub.Of<IWhatsAppConversationReader>(new()
        {
            [nameof(IWhatsAppConversationReader.ListLiveNoticeRoutesAsync)] = _ =>
                Task.FromResult<IReadOnlyList<WhatsAppLiveNoticeRouteRow>>([]),
        });
        var liveNotices = new WhatsAppLiveNoticeIssuer(liveOutbox, tenant, convReader);
        var messages = new WhatsAppConversationMessageWriter(chats, null!, null!, liveNotices,
            new WhatsAppFormActionSettlementWriter(null!, []), waitingNotices: null!);
        var currentUser = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_" + nameof(ICurrentUser.UserId)] = _ => (Guid?)actorUserId,
            ["get_" + nameof(ICurrentUser.Access)] = _ => (Access?)Access.Business,
        });
        return new WhatsAppConversationEditor(chats, null!, teamGuard, null!, null!, messages, attendance, currentUser, clock);
    }
}
