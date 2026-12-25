using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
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
/// La vuelta horaria del vencimiento de las invitaciones: cuándo vale la pena pedir otra tanda y qué lleva cada entrada.
/// </summary>
public sealed class InvitationExpiryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 15, 0, TimeSpan.Zero);

    /// <summary>
    /// Incompleta, no queda otra. Llena, puede quedar, salvo que no haya registrado ninguna: pedirla de nuevo traería las mismas.
    /// </summary>
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(InvitationExpiryService.BatchSize - 1, InvitationExpiryService.BatchSize - 1, false)]
    [InlineData(InvitationExpiryService.BatchSize, InvitationExpiryService.BatchSize, true)]
    [InlineData(InvitationExpiryService.BatchSize, 1, true)]
    [InlineData(InvitationExpiryService.BatchSize, 0, false)]
    public async Task Another_batch_follows_only_a_full_one_that_recorded_something(int listed, int claimed, bool expected)
    {
        Invitation[] expired = [.. Enumerable.Range(0, listed).Select(_ => Expired(Guid.CreateVersion7()))];
        var entries = new List<object?[]>();

        var result = await Service(expired, claimed, [], entries).RecordExpiredAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Value);
        Assert.Equal(expired.Take(claimed).Select(invitation => invitation.Id), entries.Select(entry => (Guid)entry[2]!));
        // La que otra transacción está cerrando o registrando no se toca.
        Assert.Equal(claimed, expired.Count(invitation => invitation.ExpiryRecordedAtUtc == Now.UtcDateTime));
    }

    [Fact]
    public async Task Each_entry_is_from_the_system_on_the_expiry_date_with_the_active_companies_of_the_person()
    {
        var memberId = Guid.CreateVersion7();
        var active = CompanyMembership.Create(Guid.CreateVersion7(), memberId).Value;
        var left = CompanyMembership.Create(Guid.CreateVersion7(), memberId).Value;
        left.SetStatus(CompanyMembershipStatus.Inactive);
        var expired = Expired(memberId);
        var entries = new List<object?[]>();

        await Service([expired], 1, [active, left], entries).RecordExpiredAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(entries);
        Assert.Equal([AuditAction.Updated, nameof(Invitation), expired.Id], entry[..3]);
        var companies = Assert.IsType<Dictionary<string, object?>>(
            Assert.IsType<Dictionary<string, object?>>(entry[3])[AuditChangeKeys.CompanyIds]);
        Assert.Equal([active.CompanyId], Assert.IsType<Guid[]>(companies["new"]));
        Assert.Equal(expired.ExpiresAtUtc, entry[4]);
        Assert.Equal(true, entry[5]);
    }

    private static InvitationExpiryService Service(Invitation[] expired, int claimed, CompanyMembership[] memberships,
        List<object?[]> entries)
    {
        var invitations = InterfaceStub.Of<IInvitationRepository>(new()
        {
            [nameof(IInvitationRepository.ListUnrecordedExpiriesAsync)] = _ => Task.FromResult<IReadOnlyList<Invitation>>(expired),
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
                entries.Add([.. arguments]);
                return null;
            },
        });
        return new InvitationExpiryService(invitations, new InvitationExpiryWriter(invitations, companies, audit),
            new FakeUnitOfWork(), new FakeTimeProvider(Now), NullLogger<InvitationExpiryService>.Instance);
    }

    private static Invitation Expired(Guid memberId) => Invitation.Issue(memberId, Guid.CreateVersion7(),
        Email.Create("invitada@example.test").Value, InvitationChannel.Email, "hash", Now.UtcDateTime.AddDays(-8), TimeSpan.FromDays(7));
}
