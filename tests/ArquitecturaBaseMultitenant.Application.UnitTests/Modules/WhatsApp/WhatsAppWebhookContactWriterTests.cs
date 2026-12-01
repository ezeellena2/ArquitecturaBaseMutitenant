using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// KAN-110: el dueño del teléfono se lee para saber qué cuenta bloquear y se relee con los locks tomados. El borrado definitivo
/// de la cuenta quita sus métodos con el lock de la cuenta y sin el del teléfono, así que lo leído antes puede no existir más.
/// </summary>
public sealed class WhatsAppWebhookContactWriterTests
{
    private const string Phone = "+5491134567890";
    private static readonly DateTime NowUtc = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_confirmed_under_the_locks_links_the_contact()
    {
        var identity = new IdentityTestStore();
        var owner = AddVerifiedPhone(identity, Guid.NewGuid());
        var accounts = new AccountLocks(_ => { });

        var (owners, contact) = await WriteAsync(identity, accounts);

        Assert.Equal([owner.UserId], accounts.Locked);
        Assert.Equal(new LoginMethodLookup(owner.Id, owner.UserId, NowUtc), owners[Phone]);
        Assert.Equal(owner.Id, contact.MethodId);
        Assert.Equal(owner.UserId, contact.UserId);
    }

    [Fact]
    public async Task Owner_removed_while_waiting_for_the_account_lock_leaves_the_contact_unlinked()
    {
        var identity = new IdentityTestStore();
        var owner = AddVerifiedPhone(identity, Guid.NewGuid());
        // La baja de la cuenta confirma mientras el webhook espera su lock: el método leído antes ya no existe.
        var accounts = new AccountLocks(_ => identity.Methods.Remove(owner));

        var (owners, contact) = await WriteAsync(identity, accounts);

        Assert.Equal([owner.UserId], accounts.Locked);
        Assert.Null(owners[Phone]);
        Assert.Null(contact.MethodId);
        Assert.Null(contact.UserId);
    }

    [Fact]
    public async Task Owner_replaced_by_an_account_that_is_not_locked_leaves_the_contact_unlinked()
    {
        var identity = new IdentityTestStore();
        var first = AddVerifiedPhone(identity, Guid.NewGuid());
        var accounts = new AccountLocks(_ =>
        {
            identity.Methods.Remove(first);
            AddVerifiedPhone(identity, Guid.NewGuid());
        });

        var (owners, contact) = await WriteAsync(identity, accounts);

        Assert.Equal([first.UserId], accounts.Locked);
        Assert.Null(owners[Phone]);
        Assert.Null(contact.MethodId);
        Assert.Null(contact.UserId);
    }

    private static async Task<(Dictionary<string, LoginMethodLookup?> Owners, WhatsAppContact Contact)> WriteAsync(
        IdentityTestStore identity, AccountLocks accounts)
    {
        var writer = new WhatsAppWebhookContactWriter(new InMemoryContacts(), identity, identity, accounts);
        var owners = await writer.LockAndFindOwnersAsync([Phone], Ct);
        var contact = await writer.ResolveAsync(Phone, new Dictionary<string, WhatsAppContact>(StringComparer.Ordinal),
            owners, NowUtc, Ct);
        return (owners, contact);
    }

    private static LoginMethod AddVerifiedPhone(IdentityTestStore identity, Guid userId)
    {
        var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(Phone).Value);
        method.Verify(NowUtc);
        identity.Methods.Add(method);
        return method;
    }

    /// <summary>El lock de la cuenta, con lo que otra transacción confirma mientras este lo espera.</summary>
    private sealed class AccountLocks(Action<Guid> whileWaiting) : ILoginMethodRepository
    {
        internal List<Guid> Locked { get; } = [];

        public Task LockUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            whileWaiting(userId);
            Locked.Add(userId);
            return Task.CompletedTask;
        }

        public Task<LoginMethodRow?> GetIdentityHintAsync(Guid userId, Guid methodId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<LoginMethod?> GetByIdForUserAsync(Guid userId, Guid methodId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<LoginMethod>> ListByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task ClearPrimaryAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LoginMethod?> GetByIdAsync(Guid methodId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<LoginMethod>> ListVerifiedByEmailDomainAsync(OrganizationEmailDomain domain,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public void Add(LoginMethod method) => throw new NotSupportedException();
        public void Remove(LoginMethod method) => throw new NotSupportedException();
    }

    private sealed class InMemoryContacts : IWhatsAppContactRepository
    {
        internal Dictionary<string, WhatsAppContact> Rows { get; } = new(StringComparer.Ordinal);

        public Task LockAsync(string waId, CancellationToken ct) => Task.CompletedTask;
        public Task<WhatsAppContact?> GetAsync(string waId, CancellationToken ct) => Task.FromResult(Rows.GetValueOrDefault(waId));
        public Task<IReadOnlyList<WhatsAppContact>> ListByMethodAsync(Guid methodId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<string>> ListNumbersByUserAsync(Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public void Add(WhatsAppContact contact) => Rows.Add(contact.WaId, contact);
        public void Remove(WhatsAppContact contact) => throw new NotSupportedException();
    }
}
