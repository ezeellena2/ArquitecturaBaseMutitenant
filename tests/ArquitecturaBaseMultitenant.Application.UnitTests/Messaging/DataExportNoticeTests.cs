using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Messaging;

/// <summary>La exportación se procesa sin organización y la descarga solo se avisa al correo vigente de la cuenta.</summary>
public sealed class DataExportNoticeTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 28, 16, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("identity.prepare-data-export", "files", true)]
    [InlineData("identity.expire-data-export", "work", false)]
    public void Export_work_is_global_and_uses_the_expected_queue(string identity, string queue, bool requiresKeyRing)
    {
        var message = Assert.Single(new LegalQueuedMessageContributor().Messages, entry => entry.Identity == identity);
        Assert.True(message.RunsAsPlatform);
        Assert.Equal(queue, message.Queue);
        Assert.Equal("accounts", message.Function);
        Assert.Equal(requiresKeyRing, message.RequiresKeyRing);
    }

    [Fact]
    public void Expiration_can_be_retried_for_a_day_after_interruption()
    {
        var message = Assert.Single(new LegalQueuedMessageContributor().Messages,
            entry => entry.Identity == "identity.expire-data-export");
        Assert.Equal(QueuedMessageInterruption.Retry, message.OnInterruption);
        Assert.True(message.RetryDelays.Aggregate(TimeSpan.Zero, (sum, delay) => sum + delay) >= TimeSpan.FromDays(1));
    }

    [Fact]
    public async Task Google_contact_receives_one_account_link_without_provider_subject_or_attachment()
    {
        var userId = Guid.NewGuid();
        var exportId = Guid.NewGuid();
        var account = new UserAccountRow(userId, "Ana", "es-AR", "UTC", UserStatus.Active, false, null, null);
        var contact = Email.Create("ana@example.test").Value;
        var google = LoginMethod.CreateGoogle(userId, "provider-id", contact);
        google.Verify(NowUtc);
        var rows = new[] { new LoginMethodRow(google.Id, google.Type, google.Value, true, NowUtc, null, contact) };
        var methods = InterfaceStub.Of<ILoginMethodRepository>(new()
        {
            [nameof(ILoginMethodRepository.ListByUserIdAsync)] = _ => Task.FromResult<IReadOnlyList<LoginMethod>>([google]),
            [nameof(ILoginMethodRepository.GetByIdForUserAsync)] = args =>
            {
                Assert.Equal(userId, args[0]);
                Assert.Equal(google.Id, args[1]);
                return Task.FromResult<LoginMethod?>(google);
            },
        });
        var sent = new List<AccountNotice>();
        var email = InterfaceStub.Of<IAccountNoticeChannel>(new()
        {
            ["get_MethodType"] = _ => LoginMethodType.Email,
            ["get_Key"] = _ => "email",
            [nameof(IAccountNoticeChannel.EnqueueAsync)] = args =>
            {
                Assert.Equal(userId, args[0]);
                Assert.Equal(contact.Value, args[1]);
                sent.Add(Assert.IsType<AccountNotice.DataExportReady>(args[2]));
                return Task.FromResult<Guid?>(Guid.NewGuid());
            },
        });
        var issuer = new AccountNoticeIssuer([email], new UserCultureResolver(new JsonReferenceDataCatalog()));
        var notifier = new DataExportNotifier(Reader(rows), methods, Availability(), issuer, new Origin(), new FakePrivacyKeyHasher());

        var recipient = await notifier.FindRecipientAsync(userId, Ct);
        Assert.Same(google, recipient);
        await notifier.ReadyAsync(account, recipient!, exportId, NowUtc.AddHours(48), Ct);

        var notice = Assert.IsType<AccountNotice.DataExportReady>(Assert.Single(sent));
        Assert.Equal($"https://example.test/cuenta?dataExport={exportId:D}", notice.ActionUrl);
        Assert.Equal(NowUtc.AddHours(48), notice.ExpiresAtUtc);
        Assert.Equal(account.TimeZoneId, notice.TimeZoneId);
        Assert.DoesNotContain(notice.ActionUrl, notice.ToString(), StringComparison.Ordinal);

        var pending = DataExport.Request(userId, notifier.RecipientKey(google), NowUtc);
        Assert.Same(google, await notifier.FindConfirmedAsync(pending, Ct));
        google.UpdateGoogleContact(Email.Create("changed@example.test").Value);
        Assert.Null(await notifier.FindConfirmedAsync(pending, Ct));
    }

    [Fact]
    public async Task Dispatch_rechecks_the_same_active_owner_and_destination_every_time()
    {
        var owner = Guid.NewGuid();
        var message = Guid.NewGuid();
        var method = new LoginMethodRow(Guid.NewGuid(), LoginMethodType.Email, "ana@example.test", true, NowUtc, null);
        var account = new UserAccountRow(owner, null, "es-AR", "UTC", UserStatus.Active, false, null, null);
        var users = InterfaceStub.Of<IUserRepository>(new()
        {
            [nameof(IUserRepository.GetByIdAsync)] = args => Task.FromResult<UserAccountRow?>(owner.Equals(args[0]) ? account : null),
        });
        var notices = InterfaceStub.Of<IDataExportNoticeReader>(new()
        {
            [nameof(IDataExportNoticeReader.FindOwnerAsync)] = args => Task.FromResult<Guid?>(message.Equals(args[0]) ? owner : null),
        });
        var methods = new List<LoginMethodRow> { method };
        var policy = new DataExportDeliveryPolicy(notices, users, Reader(methods), Availability(), new FakeTimeProvider());

        Assert.True(await policy.AllowsAsync(message, null, method.Value, Ct));
        Assert.False(await policy.AllowsAsync(Guid.NewGuid(), null, method.Value, Ct));
        Assert.False(await policy.AllowsAsync(message, Guid.NewGuid(), method.Value, Ct));
        Assert.False(await policy.AllowsAsync(message, null, "other@example.test", Ct));
        methods[0] = method with { IsPrimary = false };
        methods.Add(method with { Id = Guid.NewGuid(), Value = "new-primary@example.test" });
        Assert.True(await policy.AllowsAsync(message, null, method.Value, Ct));
        methods.RemoveAt(0);
        Assert.False(await policy.AllowsAsync(message, null, method.Value, Ct));
        methods.Clear();
        Assert.False(await policy.AllowsAsync(message, null, method.Value, Ct));
        methods.Add(method with { VerifiedAtUtc = null });
        Assert.False(await policy.AllowsAsync(message, null, method.Value, Ct));
        methods[0] = method;
        account = account with { Status = UserStatus.PendingDeletion };
        Assert.False(await policy.AllowsAsync(message, null, method.Value, Ct));
    }

    private static LoginMethodAvailabilityPolicy Availability() =>
        new([new EmailLoginCodeChannel(null!, null!, TimeProvider.System)], null!, null!);

    private static ILoginMethodReader Reader(IReadOnlyList<LoginMethodRow> methods) =>
        InterfaceStub.Of<ILoginMethodReader>(new()
        {
            [nameof(ILoginMethodReader.ListByUserIdAsync)] = _ => Task.FromResult(methods),
        });

    private sealed class Origin : IPublicOrigin
    {
        public Uri? Value => new("https://example.test");
    }
}
