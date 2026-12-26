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
/// El aviso del vencimiento de las invitaciones: cuándo vale la pena pedir otra tanda, cuándo vuelve y qué lleva cada entrada.
/// </summary>
public sealed class InvitationExpiryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 15, 0, TimeSpan.Zero);

    /// <summary>
    /// Incompleta, no queda otra. Llena, se pide la siguiente, salvo que no haya registrado ninguna: traería las mismas. Lo que otra
    /// transacción tenía tomado no se toca, y el aviso vuelve enseguida por eso.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(InvitationExpiryService.BatchSize - 1, InvitationExpiryService.BatchSize - 1, 1)]
    [InlineData(InvitationExpiryService.BatchSize, InvitationExpiryService.BatchSize, 2)]
    [InlineData(InvitationExpiryService.BatchSize, 1, 2)]
    [InlineData(InvitationExpiryService.BatchSize, 0, 1)]
    public async Task Another_batch_follows_only_a_full_one_that_recorded_something(int listed, int claimed, int batches)
    {
        Invitation[] expired = [.. Enumerable.Range(0, listed).Select(_ => Expired(Guid.CreateVersion7()))];
        var world = new World(expired, claimed, []);

        Assert.True((await world.Service.ConsumeAsync(Notice, TestContext.Current.CancellationToken)).IsSuccess);

        Assert.Equal(batches, world.Batches);
        Assert.Equal(expired.Take(claimed).Select(invitation => invitation.Id), world.Entries.Select(entry => (Guid)entry[2]!));
        Assert.Equal(claimed, expired.Count(invitation => invitation.ExpiryRecordedAtUtc == Now.UtcDateTime));
        Assert.Equal(listed == claimed ? 0 : 1, world.Sent.Count);
        Assert.All(world.Sent, sent =>
        {
            Assert.Same(Notice, sent.Message);
            Assert.Equal(InvitationExpiryService.BusyWait, sent.Delay);
        });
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
                [nameof(IInvitationRepository.ListUnrecordedExpiriesAsync)] = _ => Task.FromResult<IReadOnlyList<Invitation>>(
                    Batches++ == 0 ? expired : []),
                [nameof(IInvitationRepository.ClaimUnrecordedExpiriesAsync)] = arguments => Task.FromResult<IReadOnlyList<Guid>>(
                    [.. ((IReadOnlyCollection<Guid>)arguments[0]!).Take(claimed)]),
                [nameof(IInvitationRepository.HasUnrecordedExpiryAsync)] = _ => Task.FromResult(
                    expired.Any(invitation => invitation.ExpiryRecordedAtUtc is null)),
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
