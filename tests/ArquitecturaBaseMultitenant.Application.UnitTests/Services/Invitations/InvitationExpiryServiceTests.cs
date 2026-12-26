using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Invitations;

/// <summary>
/// El aviso del vencimiento de las invitaciones: cuándo deja otro para la tanda siguiente, cuándo vuelve y qué lleva cada entrada.
/// </summary>
public sealed class InvitationExpiryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 15, 0, TimeSpan.Zero);

    /// <summary>
    /// Cada aviso anota una tanda. Incompleta, no queda otra. Llena, deja enseguida el siguiente, salvo que no haya registrado ninguna: traería
    /// las mismas. Lo que otra transacción tenía tomado no se toca, y el aviso vuelve un rato después por eso.
    /// </summary>
    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(InvitationExpiryService.BatchSize - 1, InvitationExpiryService.BatchSize - 1, null)]
    [InlineData(InvitationExpiryService.BatchSize - 1, 1, 30)]
    [InlineData(InvitationExpiryService.BatchSize, InvitationExpiryService.BatchSize, 0)]
    [InlineData(InvitationExpiryService.BatchSize, 1, 0)]
    [InlineData(InvitationExpiryService.BatchSize, 0, 30)]
    public async Task Another_notice_follows_a_full_batch_and_what_someone_else_is_closing(int listed, int claimed, int? secondsLater)
    {
        Invitation[] expired = [.. Enumerable.Range(0, listed).Select(_ => Expired(Guid.CreateVersion7()))];
        var world = new World(expired, claimed, []);

        Assert.True((await world.Service.ConsumeAsync(Notice, TestContext.Current.CancellationToken)).IsSuccess);

        Assert.Equal(1, world.Batches);
        Assert.Equal(expired.Take(claimed).Select(invitation => invitation.Id), world.Entries.Select(entry => (Guid)entry[2]!));
        Assert.Equal(claimed, expired.Count(invitation => invitation.ExpiryRecordedAtUtc == Now.UtcDateTime));
        if (secondsLater is not { } seconds)
        {
            Assert.Empty(world.Sent);
            return;
        }

        var (message, delay) = Assert.Single(world.Sent);
        Assert.Same(Notice, message);
        Assert.Equal(TimeSpan.FromSeconds(seconds), delay);
    }

    /// <summary>El reloj de la copia que lo recibe atrasa: todavía no venció nada acá, así que vuelve a su hora en vez de darse por hecho.</summary>
    [Fact]
    public async Task A_notice_that_arrives_before_its_time_comes_back_at_that_time()
    {
        var world = new World([Expired(Guid.CreateVersion7())], 1, []);
        var early = Notice with { DueUtc = Now.UtcDateTime.AddSeconds(5) };

        Assert.True((await world.Service.ConsumeAsync(early, TestContext.Current.CancellationToken)).IsSuccess);

        Assert.Equal(0, world.Batches);
        var (message, delay) = Assert.Single(world.Sent);
        Assert.Same(early, message);
        Assert.InRange(delay, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// Al arrancar una copia vuelve el aviso de lo que todavía no venció, uno por minuto en que vence alguna, y uno solo, que sale enseguida, por
    /// todo lo que ya venció: ese anota lo de toda la organización.
    /// </summary>
    [Fact]
    public async Task Starting_a_copy_leaves_one_notice_per_minute_ahead_and_a_single_one_for_everything_overdue()
    {
        var now = Now.UtcDateTime;
        var world = new World([], 0, [])
        {
            Dates = [now.AddDays(-2), now.AddDays(-1), now, now.AddDays(3).AddSeconds(5), now.AddDays(3).AddSeconds(40), now.AddDays(5)],
        };

        var next = await world.Service.RequestPendingAsync(after: null, TestContext.Current.CancellationToken);

        Assert.Null(next.Value);
        var sent = world.Sent.Select(notice => (Assert.IsType<CheckInvitationExpiries>(notice.Message), notice.Delay)).ToArray();
        Assert.All(sent, notice => Assert.Equal(Notice.TenantId, notice.Item1.TenantId));
        Assert.True(sent[0].Item1.DueUtc <= now);
        Assert.Equal(TimeSpan.Zero, sent[0].Delay);
        Assert.Equal([now.AddDays(3).AddMinutes(1), now.AddDays(5)], sent[1..].Select(notice => notice.Item1.DueUtc));
        Assert.All(sent[1..], notice => Assert.InRange(notice.Delay, notice.Item1.DueUtc - now, notice.Item1.DueUtc - now + TimeSpan.FromSeconds(10)));
    }

    /// <summary>Con miles de invitaciones va por páginas: cada una sigue donde quedó la anterior, y lo vencido no se vuelve a pedir.</summary>
    [Fact]
    public async Task Starting_a_copy_goes_through_the_dates_page_by_page()
    {
        var now = Now.UtcDateTime;
        var world = new World([], 0, [])
        {
            Dates = [now.AddDays(-1), .. Enumerable.Range(1, InvitationExpiryService.DatesPageSize + 1).Select(minute => now.AddMinutes(minute))],
        };

        var next = await world.Service.RequestPendingAsync(after: null, TestContext.Current.CancellationToken);
        Assert.Equal(now.AddMinutes(InvitationExpiryService.DatesPageSize), next.Value);
        Assert.Equal(1 + InvitationExpiryService.DatesPageSize, world.Sent.Count);
        world.Sent.Clear();

        Assert.Null((await world.Service.RequestPendingAsync(next.Value, TestContext.Current.CancellationToken)).Value);
        Assert.Equal(now.AddMinutes(InvitationExpiryService.DatesPageSize + 1), Assert.IsType<CheckInvitationExpiries>(Assert.Single(world.Sent).Message).DueUtc);
    }

    [Fact]
    public async Task Each_entry_is_from_the_system_on_the_expiry_date_with_the_active_companies_of_the_person()
    {
        var memberId = Guid.CreateVersion7();
        var active = CompanyMembership.Create(Guid.CreateVersion7(), memberId).Value;
        var left = CompanyMembership.Create(Guid.CreateVersion7(), memberId).Value;
        left.SetStatus(CompanyMembershipStatus.Inactive);
        var expired = Expired(memberId);
        var world = new World([expired], 1, [active, left]);

        Assert.True((await world.Service.ConsumeAsync(Notice, TestContext.Current.CancellationToken)).IsSuccess);

        var entry = Assert.Single(world.Entries);
        Assert.Equal([AuditAction.Updated, nameof(Invitation), expired.Id], entry[..3]);
        var companies = Assert.IsType<Dictionary<string, object?>>(
            Assert.IsType<Dictionary<string, object?>>(entry[3])[AuditChangeKeys.CompanyIds]);
        Assert.Equal([active.CompanyId], Assert.IsType<Guid[]>(companies["new"]));
        Assert.Equal(expired.ExpiresAtUtc, entry[4]);
        Assert.Equal(true, entry[5]);
    }

    private static CheckInvitationExpiries Notice { get; } = new(Guid.CreateVersion7(), Now.UtcDateTime);

    private sealed class World : IMessageQueue
    {
        internal World(Invitation[] expired, int claimed, CompanyMembership[] memberships)
        {
            var invitations = InterfaceStub.Of<IInvitationRepository>(new()
            {
                [nameof(IInvitationRepository.ListUnrecordedExpiriesAsync)] = _ =>
                {
                    Batches++;
                    return Task.FromResult<IReadOnlyList<Invitation>>(expired);
                },
                [nameof(IInvitationRepository.ClaimUnrecordedExpiriesAsync)] = arguments => Task.FromResult<IReadOnlyList<Guid>>(
                    [.. ((IReadOnlyCollection<Guid>)arguments[0]!).Take(claimed)]),
                [nameof(IInvitationRepository.ListUnrecordedExpiryDatesAsync)] = arguments => Task.FromResult<IReadOnlyList<DateTime>>(
                    [.. Dates.Where(date => arguments[0] is not DateTime after || date > after).Order().Take((int)arguments[1]!)]),
            });
            var companies = InterfaceStub.Of<ICompanyMembershipRepository>(new()
            {
                [nameof(ICompanyMembershipRepository.ListForMemberAsync)] =
                    _ => Task.FromResult<IReadOnlyList<CompanyMembership>>(memberships),
            });
            var audit = InterfaceStub.Of<IAuditLog>(new()
            {
                [nameof(IAuditLog.Record)] = arguments =>
                {
                    Entries.Add([.. arguments]);
                    return null;
                },
            });
            Service = new InvitationExpiryService(invitations, new InvitationExpiryWriter(invitations, companies, audit), this,
                new FakeTenantContext { TenantId = Notice.TenantId }, new FakeUnitOfWork(), new FakeTimeProvider(Now),
                NullLogger<InvitationExpiryService>.Instance);
        }

        internal InvitationExpiryService Service { get; }
        internal int Batches { get; private set; }
        internal IReadOnlyList<DateTime> Dates { get; init; } = [];
        internal List<object?[]> Entries { get; } = [];
        internal List<(IQueuedMessage Message, TimeSpan Delay)> Sent { get; } = [];

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
            SendAsync(message, TimeSpan.Zero, cancellationToken);

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            Sent.Add((message, delay));
            return Task.CompletedTask;
        }
    }

    private static Invitation Expired(Guid memberId) => Invitation.Issue(memberId, Guid.CreateVersion7(),
        Email.Create("invitada@example.test").Value, InvitationChannel.Email, "hash", Now.UtcDateTime.AddDays(-8), TimeSpan.FromDays(7));
}
