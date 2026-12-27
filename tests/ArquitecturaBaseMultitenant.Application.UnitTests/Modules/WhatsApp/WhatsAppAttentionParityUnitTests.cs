using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// KAN-61 + KAN-64 + KAN-189: contrato de sin tomar separado de Plataforma y resuelto sobre la misma instancia por pedido;
/// validaciones y locks de integrantes/operadores y de <c>platform.whatsapp.attend</c> adentro de la única UoW del servicio.
/// </summary>
public sealed class WhatsAppAttentionParityUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Untaken_contract_is_separated_from_shared_and_platform_conversation_contracts_and_shares_scoped_instance()
    {
        Assert.Null(typeof(IWhatsAppConversationService).GetMethod(nameof(IWhatsAppUntakenService.GetUntakenAsync)));
        Assert.Null(typeof(IPlatformWhatsAppConversationService).GetMethod(nameof(IWhatsAppUntakenService.GetUntakenAsync)));
        Assert.NotNull(typeof(IWhatsAppUntakenService).GetMethod(nameof(IWhatsAppUntakenService.GetUntakenAsync)));

        var services = new ServiceCollection();
        services.AddWhatsAppModule();

        var concrete = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(WhatsAppConversationService));
        Assert.Equal(ServiceLifetime.Scoped, concrete.Lifetime);

        // Las dos inscripciones del módulo, tal cual, sobre una instancia centinela por scope en lugar de la real (que pide
        // toda la persistencia): las dos interfaces tienen que dar la misma en un pedido y otra en el siguiente.
        IServiceCollection probe = new ServiceCollection();
        probe.AddScoped(_ => (WhatsAppConversationService)RuntimeHelpers.GetUninitializedObject(typeof(WhatsAppConversationService)));
        probe.Add(Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IWhatsAppConversationService)));
        probe.Add(Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IWhatsAppUntakenService)));
        using var provider = probe.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using var first = provider.CreateScope();
        var conversations = first.ServiceProvider.GetRequiredService<IWhatsAppConversationService>();
        var untaken = first.ServiceProvider.GetRequiredService<IWhatsAppUntakenService>();
        Assert.Same(conversations, untaken);
        Assert.Same(first.ServiceProvider.GetRequiredService<WhatsAppConversationService>(), conversations);

        using var second = provider.CreateScope();
        Assert.NotSame(conversations, second.ServiceProvider.GetRequiredService<IWhatsAppUntakenService>());
    }

    [Fact]
    public async Task Organization_team_create_and_update_lock_and_validate_members_inside_the_single_unit_of_work()
    {
        using var fixture = new ServiceFixture<WhatsAppTeamService>(
            new CreateWhatsAppTeamRequestValidator(), new UpdateWhatsAppTeamRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var memberId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var reader = new RecordingTeamReader(unitOfWork, new WhatsAppTeamMemberRow(memberId, userId));
        var chats = new RecordingChatRepository(unitOfWork) { DeactivateAfterLock = () => reader.ActiveMembers.Clear() };
        var teams = new RecordingTeamRepository(unitOfWork);
        var responses = new WhatsAppTeamResponseBuilder(reader, new EmptyDisplayNames(), new EmptyOperatorsDisplay(), null!);
        var writer = new WhatsAppTeamWriter(teams, null!, reader, null!, null!, chats, null!, null!);
        var service = new WhatsAppTeamService(writer, responses, null!, unitOfWork, fixture.Validator, fixture.TimeProvider, fixture.Logger,
            teams, null!);

        var created = await service.CreateAsync(new("Ventas", WhatsAppInbox.Customers, [memberId], null), Ct);

        Assert.True(created.IsFailure);
        Assert.Equal("memberIds", Assert.Single(Assert.IsType<ValidationError>(created.Error).Errors).Key);
        Assert.Equal((1, 0, 1), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(1, chats.LockCalls);

        var existing = WhatsAppTeam.Create("Soporte", WhatsAppInbox.Customers, null, []);
        teams.Stored = existing;
        reader.ActiveMembers.Add(new WhatsAppTeamMemberRow(memberId, userId));
        var updated = await service.UpdateAsync(existing.Id, new("Soporte", [memberId], null, 0), Ct);

        Assert.True(updated.IsFailure);
        Assert.Equal("memberIds", Assert.Single(Assert.IsType<ValidationError>(updated.Error).Errors).Key);
        Assert.Equal((2, 0, 2), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(2, chats.LockCalls);
    }

    [Fact]
    public async Task Platform_team_create_and_update_lock_and_validate_operators_inside_the_single_unit_of_work()
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppTeamService>(
            new CreateWhatsAppTeamRequestValidator(), new UpdateWhatsAppTeamRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var operatorId = Guid.NewGuid();
        var operatorAccounts = new RecordingOperatorsDisplay(unitOfWork, operatorId);
        var platformChats = new RecordingPlatformChatRepository(unitOfWork)
        {
            OnLockOperators = () => operatorAccounts.Operators.Remove(operatorId),
        };
        var platformTeams = new RecordingPlatformTeamRepository(unitOfWork);
        var reader = new RecordingTeamReader(unitOfWork);
        var responses = new WhatsAppTeamResponseBuilder(reader, new EmptyDisplayNames(), new EmptyOperatorsDisplay(), null!);
        var operators = new PlatformWhatsAppOperatorResolver(null!, new LoginMethodAvailabilityPolicy([], new DisabledGoogle(), null!),
            operatorAccounts, fixture.TimeProvider);
        var events = new RecordingSecurityEvents();
        var audit = new PlatformWhatsAppAuditWriter(new FixedUser(operatorId), events, new EmptyRequestInfo(), fixture.TimeProvider);
        var writer = new WhatsAppTeamWriter(null!, platformTeams, reader, null!, null!, null!, platformChats, operators);
        var service = new PlatformWhatsAppTeamService(writer, responses, operators, audit, unitOfWork, fixture.Validator,
            fixture.TimeProvider, fixture.Logger);

        var created = await service.CreateAsync(new("Mesa", null, [operatorId], null), Ct);

        Assert.True(created.IsFailure);
        Assert.Equal("memberIds", Assert.Single(Assert.IsType<ValidationError>(created.Error).Errors).Key);
        Assert.Equal((1, 0, 1), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(1, platformChats.OperatorLocks);
        Assert.Equal(1, operatorAccounts.Reads);
        Assert.Empty(events.Added);

        var existing = PlatformWhatsAppTeam.Create("Mesa", null, []);
        platformTeams.Stored = existing;
        operatorAccounts.Operators.Add(operatorId);
        var updated = await service.UpdateAsync(existing.Id, new("Mesa", [operatorId], null, 0), Ct);

        Assert.True(updated.IsFailure);
        Assert.Equal("memberIds", Assert.Single(Assert.IsType<ValidationError>(updated.Error).Errors).Key);
        Assert.Equal((2, 0, 2), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(2, platformChats.OperatorLocks);
        Assert.Equal(2, operatorAccounts.Reads);
        Assert.Empty(events.Added);
    }

    [Fact]
    public async Task Platform_conversation_transfer_locks_and_checks_attend_permission_inside_the_single_unit_of_work()
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppConversationService>(new TransferWhatsAppConversationRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var actorId = Guid.NewGuid();
        var manageOnlyOperator = Guid.NewGuid();
        var attendOperator = Guid.NewGuid();
        var chat = PlatformWhatsAppChat.Create(Guid.NewGuid(), PhoneNumber.Create("+5491134567890").Value,
            fixture.TimeProvider.GetUtcNow().UtcDateTime);
        var platformChats = new RecordingPlatformChatRepository(unitOfWork) { Chat = chat };
        var platformPermissions = new RecordingPlatformPermissionService(unitOfWork,
            new Dictionary<Guid, string[]>
            {
                [manageOnlyOperator] = [PlatformPermissions.WhatsApp.Manage],
                [attendOperator] = [PlatformPermissions.WhatsApp.Attend],
            });
        var reader = new StubConversationReader(chat);
        var responses = new WhatsAppConversationResponseBuilder(reader, new EmptyDisplayNames(), new FixedUser(actorId), null!,
            platformPermissions, new EmptyUserLookup(), null!, null!, fixture.TimeProvider);
        var attendance = new WhatsAppAttendancePolicy(new ActiveAccounts(), null!, platformPermissions);
        var teamReader = new RecordingTeamReader(unitOfWork);
        var teamGuard = new WhatsAppTeamGuard(new RecordingTeamRepository(unitOfWork),
            new RecordingPlatformTeamRepository(unitOfWork), teamReader);
        var stagedNotices = new RecordingWhatsAppLiveNoticeOutbox();
        var notices = new WhatsAppLiveNoticeIssuer(stagedNotices, null!, reader);
        var messageWriter = new WhatsAppConversationMessageWriter(null!, platformChats, null!, notices,
            new WhatsAppFormActionSettlementWriter(null!, []), waitingNotices: null!);
        var editor = new WhatsAppConversationEditor(null!, platformChats, teamGuard, responses, null!,
            messageWriter, attendance, new FixedUser(actorId), fixture.TimeProvider);
        var service = new PlatformWhatsAppConversationService(editor, null!, responses, unitOfWork, fixture.Validator,
            fixture.TimeProvider, fixture.Logger);

        var rejected = await service.TransferAsync(null, chat.Id, new(null, manageOnlyOperator, 0), Ct);

        Assert.True(rejected.IsFailure);
        Assert.Equal("memberId", Assert.Single(Assert.IsType<ValidationError>(rejected.Error).Errors).Key);
        Assert.Equal((1, 0, 1), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(1, platformChats.OperatorLocks);
        Assert.Null(chat.AssigneeUserId);
        Assert.Empty(stagedNotices.Items);

        var accepted = await service.TransferAsync(null, chat.Id, new(null, attendOperator, 0), Ct);

        Assert.True(accepted.IsSuccess);
        Assert.Equal((2, 1, 1), (unitOfWork.Transactions, unitOfWork.Commits, unitOfWork.Rollbacks));
        Assert.Equal(2, platformChats.OperatorLocks);
        Assert.Equal(2, platformPermissions.AttendChecksInsideTransaction);
        Assert.Equal(attendOperator, chat.AssigneeUserId);
        Assert.Equal((LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.WhatsAppPlatform, chat.Id)),
            Assert.Single(stagedNotices.Items));
    }

    /// <summary>Todas las cuentas activas: el permiso de atender es lo que decide en esta prueba.</summary>
    private sealed class ActiveAccounts : IUserStatusReader
    {
        public Task<UserStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<Guid>> ListActiveAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult(userIds);
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> ListDeletionStatesAsync(IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LockForCleanupAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class DisabledGoogle : IGoogleAvailability
    {
        public bool IsEnabled => false;
    }

    private sealed class FixedUser(Guid userId) : ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Platform;
    }

    private sealed class EmptyRequestInfo : IRequestInfo
    {
        public string? IpAddress => "127.0.0.1";
        public string? UserAgent => null;
    }

    private sealed class EmptyDisplayNames : IUserDisplayNameReader
    {
        public Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

        public Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            FindAsync(userIds, cancellationToken);
    }

    private sealed class EmptyOperatorsDisplay : IPlatformOperatorDisplayReader
    {
        public Task<IReadOnlyList<PlatformOperatorDisplayRow>> ListAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PlatformOperatorDisplayRow>>([]);
    }

    private sealed class EmptyUserLookup : IUserLookup
    {
        public Task<IReadOnlyList<Guid>> FindVerifiedUsersByEmailAsync(Email email, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<Guid?> FindVerifiedUserIdAsync(Domain.Authentication.LoginMethodType type, string normalizedValue, CancellationToken ct) =>
            Task.FromResult<Guid?>(null);

        public Task<IReadOnlyDictionary<string, Guid>> FindVerifiedUserIdsAsync(Domain.Authentication.LoginMethodType type,
            IReadOnlyCollection<string> normalizedValues, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, Guid>>(new Dictionary<string, Guid>());

        public Task<LoginMethodLookup?> FindMethodAsync(Domain.Authentication.LoginMethodType type, string value, CancellationToken ct) =>
            Task.FromResult<LoginMethodLookup?>(null);

        public Task<IReadOnlyList<LoginMethodLookup>> FindPendingMethodsAsync(Domain.Authentication.LoginMethodType type, string value,
            CancellationToken ct) => Task.FromResult<IReadOnlyList<LoginMethodLookup>>([]);

        public Task<string?> FindDisplayNameAsync(Guid userId, CancellationToken ct) => Task.FromResult<string?>(null);
    }

    private sealed class RecordingSecurityEvents : ISecurityEventRepository
    {
        public List<SecurityEvent> Added { get; } = [];
        public void Add(SecurityEvent securityEvent) => Added.Add(securityEvent);
    }

    private sealed class RecordingTeamReader(FakeUnitOfWork unitOfWork, params WhatsAppTeamMemberRow[] initial) : IWhatsAppTeamReader
    {
        public List<WhatsAppTeamMemberRow> ActiveMembers { get; } = [.. initial];

        public Task<IReadOnlyList<WhatsAppTeamMemberRow>> ListActiveMembersAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.FromResult<IReadOnlyList<WhatsAppTeamMemberRow>>(
                [.. ActiveMembers.Where(member => memberIds.Contains(member.MemberId))]);
        }

        public Task<PagedResult<WhatsAppTeamRow>> ListOrganizationAsync(WhatsAppInbox? inbox, PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppTeamRow?> FindOrganizationAsync(Guid id, CancellationToken ct) => Task.FromResult<WhatsAppTeamRow?>(null);
        public Task<PagedResult<WhatsAppTeamRow>> ListPlatformAsync(PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppTeamRow?> FindPlatformAsync(Guid id, CancellationToken ct) => Task.FromResult<WhatsAppTeamRow?>(null);
        public Task<IReadOnlyList<WhatsAppAssistantTeamAssignmentsRow>> ListAssistantAssignmentsAsync(IReadOnlyCollection<Guid> assistantIds,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTeamRow>> ListNotifyingAsync(bool platform, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListTransferMembersAsync(WhatsAppInbox? inbox, Guid? teamId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTeamMemberRow>> ListMembersOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingTeamRepository(FakeUnitOfWork unitOfWork) : IWhatsAppTeamRepository
    {
        public WhatsAppTeam? Stored { get; set; }

        public Task LockAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.CompletedTask;
        }

        public Task<WhatsAppTeam?> GetAsync(Guid id, uint? expectedVersion, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.FromResult(Stored?.Id == id ? Stored : null);
        }

        public void Add(WhatsAppTeam team)
        {
            Assert.True(unitOfWork.InTransaction);
            Stored = team;
        }

        public void Remove(WhatsAppTeam team) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTeam>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingPlatformTeamRepository(FakeUnitOfWork unitOfWork) : IPlatformWhatsAppTeamRepository
    {
        public PlatformWhatsAppTeam? Stored { get; set; }

        public Task LockAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.CompletedTask;
        }

        public Task<PlatformWhatsAppTeam?> GetAsync(Guid id, uint? expectedVersion, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.FromResult(Stored?.Id == id ? Stored : null);
        }

        public void Add(PlatformWhatsAppTeam team)
        {
            Assert.True(unitOfWork.InTransaction);
            Stored = team;
        }

        public void Remove(PlatformWhatsAppTeam team) => throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformWhatsAppTeam>> ListAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingChatRepository(FakeUnitOfWork unitOfWork) : IWhatsAppChatRepository
    {
        public Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<OrganizationTurnItem?> ClaimNextDueAsync(WhatsAppTurnItemKind kind, DateTime nowUtc, DateTime claimedUntilUtc,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<DateTime?> FindNextDueAtUtcAsync(WhatsAppTurnItemKind kind, CancellationToken ct) => throw new NotSupportedException();

        public int LockCalls { get; private set; }
        public Action? DeactivateAfterLock { get; init; }

        public Task LockAssigneesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            LockCalls++;
            DeactivateAfterLock?.Invoke();
            return Task.CompletedTask;
        }

        public Task LockAsync(Guid channelId, string waId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChat?> GetAsync(Guid channelId, string waId, WhatsAppInbox inbox, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChat?> GetForUpdateAsync(Guid id, WhatsAppInbox inbox, uint? expectedVersion, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChat?> GetByIdForUpdateAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasAvailableAssistantMenuAsync(Guid outboxId, DateTime nowUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChat?> FindForAssistantTurnAsync(Guid chatId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> HasInboundAsync(string wamid, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetByWamidAsync(string wamid, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> HasPhoneEchoSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetLastInboundAsync(Guid chatId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChat>> ListTakenByAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithLocationsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task ClearReceivedLocationsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(WhatsAppChat chat) => throw new NotSupportedException();
        public void Add(WhatsAppChatModeChange change) => throw new NotSupportedException();
        public void Add(WhatsAppChatMessage message) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds,
            CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingPlatformChatRepository(FakeUnitOfWork unitOfWork) : IPlatformWhatsAppChatRepository
    {
        public int OperatorLocks { get; private set; }
        public Action? OnLockOperators { get; init; }
        public PlatformWhatsAppChat? Chat { get; init; }

        public Task LockOperatorsAsync(CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            OperatorLocks++;
            OnLockOperators?.Invoke();
            return Task.CompletedTask;
        }

        public Task<PlatformWhatsAppChat?> GetForUpdateAsync(Guid id, uint? expectedVersion, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            return Task.FromResult(Chat?.Id == id ? Chat : null);
        }

        public Task LockAsync(Guid channelId, string waId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PlatformWhatsAppChat?> GetAsync(Guid channelId, string waId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> HasInboundAsync(string wamid, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PlatformWhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PlatformWhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformWhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformWhatsAppChat>> ListTakenByAsync(Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformWhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public void Add(PlatformWhatsAppChat chat) => throw new NotSupportedException();
        public void Add(PlatformWhatsAppChatMessage message) => throw new NotSupportedException();
        public Task<PlatformWhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformWhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds,
            CancellationToken ct) =>
            throw new NotSupportedException();
    }

    /// <summary>Las cuentas operadoras, leídas en lote y dentro de la transacción; cuenta las lecturas.</summary>
    private sealed class RecordingOperatorsDisplay(FakeUnitOfWork unitOfWork, Guid operatorId) : IPlatformOperatorDisplayReader
    {
        public HashSet<Guid> Operators { get; } = [operatorId];
        public int Reads { get; private set; }

        public Task<IReadOnlyList<PlatformOperatorDisplayRow>> ListAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
        {
            Assert.True(unitOfWork.InTransaction);
            Reads++;
            return Task.FromResult<IReadOnlyList<PlatformOperatorDisplayRow>>(
                [.. userIds.Where(Operators.Contains).Select(id => new PlatformOperatorDisplayRow(id, "Operador", null))]);
        }
    }

    private sealed class RecordingPlatformPermissionService(FakeUnitOfWork unitOfWork, Dictionary<Guid, string[]> byUser)
        : IPlatformPermissionService
    {
        public int AttendChecksInsideTransaction { get; private set; }

        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken)
        {
            if (permission == PlatformPermissions.WhatsApp.Attend)
            {
                Assert.True(unitOfWork.InTransaction);
                AttendChecksInsideTransaction++;
            }

            return Task.FromResult(byUser.TryGetValue(userId, out var found) && found.Contains(permission, StringComparer.Ordinal));
        }
    }

    private sealed class StubConversationReader(PlatformWhatsAppChat chat) : IWhatsAppConversationReader
    {
        public Task<IReadOnlyList<WhatsAppLiveNoticeRouteRow>> ListLiveNoticeRoutesAsync(IReadOnlyCollection<Guid> chatIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct) =>
            Task.FromResult(id == chat.Id
                ? new WhatsAppConversationRow(chat.Id, null, null, null, [], null, chat.WaId, chat.LastMessagePreview,
                    chat.LastMessageAtUtc, chat.AwaitingReply, chat.TeamId, null, chat.AssigneeUserId, null, chat.LastInboundAtUtc,
                    chat.ChannelId, "+5491100000000", WhatsAppNumberStatus.Connected, chat.Version, false, null, "waba-1")
                : null);

        public Task<PagedResult<WhatsAppConversationRow>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request,
            Guid currentUserId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(WhatsAppInbox? inbox, bool untakenOnly, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<WhatsAppChatMessageResponse>> ListMessagesAsync(WhatsAppInbox? inbox, Guid chatId, PagedRequest request,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListTakenCountsAsync(WhatsAppInbox? inbox, IReadOnlyCollection<Guid> userIds,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppWaitingRow>> ListWaitingAsync(bool platform, bool assistantAttends, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> ExistsOtherWaitingAsync(bool platform, Guid teamId, Guid chatId, bool assistantAttends, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> ExistsPendingOutboundAsync(Guid chatId, CancellationToken ct) => Task.FromResult(false);
        public Task<IReadOnlyDictionary<Guid, Guid>> ListSessionRecordIdsAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid>());
    }
}
