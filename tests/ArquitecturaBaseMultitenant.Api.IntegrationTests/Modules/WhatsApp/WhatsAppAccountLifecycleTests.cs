using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppAccountLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    [Fact]
    public async Task Repeated_original_owner_cleanup_leaves_the_next_owner_and_anonymous_text_intact()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var original = await WhatsAppPrivacyFixture.SeedAsync(host.Services, Ct); var next = await WhatsAppPrivacyFixture.SeedAsync(host.Services, Ct);
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            (await db.Set<WhatsAppContact>().SingleAsync(value => value.Id == original.ContactId, ct)).Link(next.MethodId, next.UserId);
        }, Ct);
        for (var repeat = 0; repeat < 2; repeat++)
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
            {
                await services.GetRequiredService<ILoginMethodRepository>().LockUserAsync(original.UserId, ct);
                var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>(), value => value.GetType().Name == "WhatsAppAccountDeletionParticipant");
                var context = new AccountDeletionContext(original.UserId, WhatsAppPrivacyFixture.NowUtc);
                await participant.ExecuteAsync(context with { TenantId = Guid.CreateVersion7() }, ct);
                await participant.ExecuteAsync(context, ct);
            }, Ct);
        await using var read = host.Services.CreateAsyncScope(); var database = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(next.UserId, (await database.Set<WhatsAppContact>().SingleAsync(value => value.Id == original.ContactId, Ct)).UserId);
        var old = await database.Set<WhatsAppMessage>().SingleAsync(value => value.Id == original.MessageId, Ct);
        Assert.Null(old.ContactId); Assert.Null(old.EncryptedText); Assert.Equal(original.UserId, old.OriginalUserId); Assert.Equal(original.MethodId, old.OriginalMethodId);
        Assert.NotNull((await database.Set<WhatsAppMessage>().SingleAsync(value => value.Id == original.AnonymousId, Ct)).EncryptedText);
        Assert.NotNull((await database.Set<WhatsAppMessage>().SingleAsync(value => value.Id == next.MessageId, Ct)).EncryptedText);
    }
    [Fact]
    public async Task Final_core_deletion_purges_phone_and_contact_but_preserves_new_encrypted_final_notice()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory, enabled: true);
        var original = await WhatsAppPrivacyFixture.SeedAsync(host.Services, Ct);
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            Assert.True((await services.GetRequiredService<IUserRepository>().RequestDeletionAsync(original.UserId, "Fixture privacy deletion",
                WhatsAppPrivacyFixture.NowUtc.AddDays(-31), 30, ct)).IsSuccess);
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(OutboxMessage.Enqueue("whatsapp", "old-encrypted-notice", WhatsAppPrivacyFixture.NowUtc, original.UserId, discardAfterUtc: WhatsAppPrivacyFixture.NowUtc.AddHours(72)));
        }, Ct);
        await using (var claimScope = host.Services.CreateAsyncScope())
        {
            var deletions = claimScope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>();
            var claimed = await deletions.ClaimAsync(original.UserId, Ct);
            Assert.True(claimed.IsSuccess); Assert.NotNull(claimed.Value); Assert.Equal(original.UserId, claimed.Value.UserId);
            var planned = await deletions.PlanAsync(claimed.Value, Ct);
            Assert.True(planned.IsSuccess);
            await using var complete = host.Services.CreateAsyncScope();
            Assert.True((await complete.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().CompleteAsync(planned.Value, Ct)).IsSuccess);
        }
        await using var read = host.Services.CreateAsyncScope(); var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(UserStatus.Deleted, (await db.Users.SingleAsync(value => value.Id == original.UserId, Ct)).Status);
        Assert.False(await db.LoginMethods.AnyAsync(value => value.UserId == original.UserId, Ct));
        Assert.False(await db.Set<WhatsAppContact>().AnyAsync(value => value.Id == original.ContactId, Ct));
        var row = await db.Set<WhatsAppMessage>().SingleAsync(value => value.Id == original.MessageId, Ct);
        Assert.Null(row.EncryptedText); Assert.Null(row.ContactId); Assert.Equal(original.UserId, row.OriginalUserId);
        var notices = await db.OutboxMessages.Where(value => value.UserId == original.UserId).ToArrayAsync(Ct);
        Assert.Equal(OutboxStatus.Cancelled, Assert.Single(notices, value => value.Status == OutboxStatus.Cancelled).Status);
        var final = Assert.Single(notices, value => value.Status == OutboxStatus.Pending);
        Assert.NotEmpty(final.EncryptedPayload); Assert.DoesNotContain(original.Phone.Value, final.EncryptedPayload, StringComparison.Ordinal);
        Assert.Contains("cuenta_eliminada", read.ServiceProvider.GetRequiredService<IPayloadProtector>().Unprotect(final.EncryptedPayload), StringComparison.Ordinal);
    }

    /// <summary>
    /// Una persona que nunca fue miembro mandó su ubicación a una organización, y en otra la dejó en un formulario sin terminar. La
    /// baja entra a las dos y a ninguna más. Cada una prueba su tabla: la retención vacía una sin tocar la otra.
    /// </summary>
    [Fact]
    public async Task Deleting_a_customer_enters_each_organization_that_holds_their_location()
    {
        await using var host = WhatsAppPrivacyFixture.Host(factory);
        var customer = await WhatsAppPrivacyFixture.SeedAsync(host.Services, Ct);
        var other = await WhatsAppPrivacyFixture.SeedAsync(host.Services, Ct);
        var (written, messageId) = await HoldLocationAsync(host.Services, customer.UserId, openForm: false);
        var (answered, sessionId) = await HoldLocationAsync(host.Services, customer.UserId, openForm: true);
        var (unrelated, otherMessageId) = await HoldLocationAsync(host.Services, other.UserId, openForm: false);
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
            Assert.True((await services.GetRequiredService<IUserRepository>().RequestDeletionAsync(customer.UserId, "Baja de un cliente",
                WhatsAppPrivacyFixture.NowUtc.AddDays(-31), 30, ct)).IsSuccess), Ct);

        AccountDeletionWork work;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var deletions = scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>();
            var claimed = await deletions.ClaimAsync(customer.UserId, Ct);
            Assert.Equal(customer.UserId, claimed.Value!.UserId);
            work = (await deletions.PlanAsync(claimed.Value, Ct)).Value;
        }

        Assert.Equal(new[] { written, answered }.Order(), work.Tenants.Select(row => row.TenantId));
        foreach (var row in work.Tenants)
        {
            await using var scope = host.Services.CreateAsyncScope();
            Assert.True((await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().ProcessTenantAsync(work, row, Ct)).IsSuccess);
        }

        await using (var complete = host.Services.CreateAsyncScope())
            Assert.True((await complete.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().CompleteAsync(work, Ct)).IsSuccess);

        var message = await ReadAsync<WhatsAppChatMessage>(host.Services, written, messageId);
        Assert.Equal((null, null), (message.Text, message.LocationAccountId));
        var session = await ReadAsync<WhatsAppFlowSession>(host.Services, answered, sessionId);
        Assert.Equal((null, null), (session.ProtectedLocation, session.LocationAccountId));
        Assert.Equal(other.UserId, (await ReadAsync<WhatsAppChatMessage>(host.Services, unrelated, otherMessageId)).LocationAccountId);
    }

    private static async Task<TRow> ReadAsync<TRow>(IServiceProvider services, Guid organizationId, Guid id) where TRow : Entity
    {
        await using var scope = services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<TRow>().AsNoTracking().SingleAsync(row => row.Id == id, Ct);
    }

    /// <summary>Una organización propia con un chat de un cliente que solo guarda su ubicación, en un mensaje o en un formulario abierto.</summary>
    private async Task<(Guid OrganizationId, Guid RowId)> HoldLocationAsync(IServiceProvider provider, Guid accountId, bool openForm)
    {
        var nowUtc = WhatsAppPrivacyFixture.NowUtc;
        var owner = await WhatsAppPrivacyFixture.SeedAsync(provider, Ct);
        var organizationId = await OrganizationJourney.StageAsync(factory,
            new AccountJourney(owner.UserId, Email.Create($"dueno-{owner.UserId:N}@example.test").Value), "Recibió una ubicación", Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(organizationId, null, phoneNumberId, "waba-" + phoneNumberId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Org ubicación", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", nowUtc);
        await WhatsAppPrivacyFixture.TransactionAsync(provider, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test channel", nowUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);

        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var contact = WhatsAppCustomer.Create(phone, nowUtc);
        var chat = WhatsAppChat.ForCustomer(channel.Id, phone, contact.Id, nowUtc);
        var message = WhatsAppChatMessage.InboundLocation(chat.Id, "wamid." + Guid.NewGuid(), null,
            "{\"latitude\":-34.6,\"longitude\":-58.4}", nowUtc, accountId);
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), Guid.NewGuid(), channel.WabaId, "Relevamiento · v1 · ab63a1f9",
            WhatsAppFlowLimits.Profile, new string('a', 64), "[]", nowUtc);
        var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, contact.Id, owner.UserId, binding.VersionId, 1, binding.Id,
            "Relevamiento", "es-AR", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), nowUtc, nowUtc.AddHours(24), null, null);
        session.RequestLocation("enc:pending");
        session.ResolveLocation("enc:point", accountId);
        object[] held = openForm ? [contact, chat, binding, session] : [contact, chat, message];
        await using var scope = provider.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AddRange(held);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (organizationId, openForm ? session.Id : message.Id);
    }
}
