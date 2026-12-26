using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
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
                InterfaceStub.Of<ITenantContext>(new()), new FakeUnitOfWork(), new FakeTimeProvider(Now), NullLogger<InvitationExpiryService>.Instance);
        }

        internal InvitationExpiryService Service { get; }
        internal int Batches { get; private set; }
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
