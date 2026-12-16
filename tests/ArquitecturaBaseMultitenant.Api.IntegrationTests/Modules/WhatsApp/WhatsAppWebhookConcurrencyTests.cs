using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-110: mide la contención concurrente de webhooks del mismo teléfono hacia dos organizaciones y de múltiples
/// teléfonos en paralelo, verificando 0 deadlocks, 0 duplicados de <see cref="WhatsAppContact"/>, preservación de
/// <c>OriginalUserId</c>/<c>OriginalMethodId</c> ante desvinculación y que el dueño de cada teléfono se lee una vez para bloquear
/// su cuenta y otra con los locks tomados, nunca por mensaje.
/// </summary>
public sealed class WhatsAppWebhookConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Secret = "webhook-concurrency-secret";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_bursts_from_same_sender_across_two_organizations_keep_zero_deadlocks_single_contact_and_original_owner()
    {
        await using var app = Host();
        var (numberA, numberB) = await StageTwoOrganizationNumbersAsync(app);

        var sharedPhone = WhatsAppAttentionJourney.NewPhone();
        var (ownerUserId, ownerMethodId) = await CreateVerifiedPhoneOwnerAsync(app, sharedPhone);

        const int perOrganization = 10;
        var wamidsA = Enumerable.Range(0, perOrganization)
            .Select(index => $"wamid.same.a.{index}.{Guid.NewGuid():N}").ToArray();
        var wamidsB = Enumerable.Range(0, perOrganization)
            .Select(index => $"wamid.same.b.{index}.{Guid.NewGuid():N}").ToArray();

        var payloads = wamidsA.Select(id => (Number: numberA, Wamid: id))
            .Zip(wamidsB.Select(id => (Number: numberB, Wamid: id)))
            .SelectMany(pair => new[] { pair.First, pair.Second })
            .ToArray();

        var responses = await Task.WhenAll(payloads.Select(async item =>
        {
            using var client = AnonymousClient(app);
            using var response = await SendSignedAsync(
                client, Envelope(item.Number, [Message(item.Wamid, sharedPhone, "Mensaje concurrente")]));
            return response.StatusCode;
        }));

        Assert.All(responses, status => Assert.Equal(HttpStatusCode.OK, status));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var contact = Assert.Single(await db.Set<WhatsAppContact>().AsNoTracking()
                .Where(row => row.WaId == sharedPhone)
                .ToArrayAsync(Ct));
            Assert.Equal(ownerUserId, contact.UserId);
            Assert.Equal(ownerMethodId, contact.MethodId);

            var allWamids = wamidsA.Concat(wamidsB).ToArray();
            var stored = await db.Set<WhatsAppMessage>().AsNoTracking()
                .Where(row => allWamids.Contains(row.Wamid))
                .ToArrayAsync(Ct);
            Assert.Equal(allWamids.Length, stored.Length);
            Assert.All(stored, row =>
            {
                Assert.Equal(contact.Id, row.ContactId);
                Assert.Equal(ownerUserId, row.OriginalUserId);
                Assert.Equal(ownerMethodId, row.OriginalMethodId);
            });
        }

        // Invariante de seguridad (WhatsAppWebhookTests:202): desvincular el teléfono no reasigna mensajes ya recibidos
        // aunque lleguen replays concurrentes.
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.LoginMethods.Remove(await db.LoginMethods.SingleAsync(method => method.Id == ownerMethodId, ct));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var replayResponses = await Task.WhenAll(payloads.Take(6).Select(async item =>
        {
            using var client = AnonymousClient(app);
            using var response = await SendSignedAsync(
                client, Envelope(item.Number, [Message(item.Wamid, sharedPhone, "Replay")]));
            return response.StatusCode;
        }));
        Assert.All(replayResponses, status => Assert.Equal(HttpStatusCode.OK, status));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var replayedWamids = payloads.Take(6).Select(item => item.Wamid).ToArray();
            var rows = await db.Set<WhatsAppMessage>().AsNoTracking()
                .Where(row => replayedWamids.Contains(row.Wamid))
                .ToArrayAsync(Ct);
            Assert.Equal(6, rows.Length);
            Assert.All(rows, row =>
            {
                Assert.Equal(ownerUserId, row.OriginalUserId);
                Assert.Equal(ownerMethodId, row.OriginalMethodId);
            });
        }
    }

    [Fact]
    public async Task Concurrent_bursts_from_multiple_distinct_senders_create_unique_contacts_without_deadlocks()
    {
        await using var app = Host();
        var (numberA, numberB) = await StageTwoOrganizationNumbersAsync(app);

        const int senderCount = 10;
        var senders = new List<(string Phone, Guid? UserId, Guid? MethodId, string Number, string Wamid)>(senderCount);
        for (var index = 0; index < senderCount; index++)
        {
            var phone = WhatsAppAttentionJourney.NewPhone();
            Guid? userId = null;
            Guid? methodId = null;
            if (index % 2 == 0)
            {
                (userId, methodId) = await CreateVerifiedPhoneOwnerAsync(app, phone);
            }

            var targetNumber = index % 2 == 0 ? numberA : numberB;
            senders.Add((phone, userId, methodId, targetNumber, $"wamid.distinct.{index}.{Guid.NewGuid():N}"));
        }

        // Dos mensajes paralelos por cada teléfono distinto, hacia ambas organizaciones.
        var requests = senders.SelectMany(sender => new[]
        {
            (sender.Phone, sender.UserId, sender.MethodId, Number: numberA, Wamid: sender.Wamid + ".a"),
            (sender.Phone, sender.UserId, sender.MethodId, Number: numberB, Wamid: sender.Wamid + ".b"),
        }).ToArray();

        var responses = await Task.WhenAll(requests.Select(async item =>
        {
            using var client = AnonymousClient(app);
            using var response = await SendSignedAsync(
                client, Envelope(item.Number, [Message(item.Wamid, item.Phone, "Paralelo")]));
            return response.StatusCode;
        }));
        Assert.All(responses, status => Assert.Equal(HttpStatusCode.OK, status));

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var phones = senders.Select(sender => sender.Phone).ToArray();
        var contacts = await db.Set<WhatsAppContact>().AsNoTracking()
            .Where(contact => phones.Contains(contact.WaId))
            .ToArrayAsync(Ct);
        Assert.Equal(senderCount, contacts.Length);

        var contactByPhone = contacts.ToDictionary(contact => contact.WaId, StringComparer.Ordinal);
        var wamids = requests.Select(request => request.Wamid).ToArray();
        var messages = await db.Set<WhatsAppMessage>().AsNoTracking()
            .Where(message => wamids.Contains(message.Wamid))
            .ToDictionaryAsync(message => message.Wamid, StringComparer.Ordinal, Ct);
        Assert.Equal(requests.Length, messages.Count);

        foreach (var request in requests)
        {
            var contact = contactByPhone[request.Phone];
            var message = messages[request.Wamid];
            Assert.Equal(contact.Id, message.ContactId);
            Assert.Equal(request.UserId, message.OriginalUserId);
            Assert.Equal(request.MethodId, message.OriginalMethodId);
        }
    }

    [Fact]
    public async Task Webhook_reads_the_owner_of_each_distinct_sender_once_to_lock_and_once_to_confirm()
    {
        var lookupProbe = new LookupProbe();
        await using var app = Host(lookupProbe);
        var (numberA, _) = await StageTwoOrganizationNumbersAsync(app);

        var sender = WhatsAppAttentionJourney.NewPhone();
        var (ownerUserId, ownerMethodId) = await CreateVerifiedPhoneOwnerAsync(app, sender);

        using var client = AnonymousClient(app);
        var prefix = Guid.NewGuid().ToString("N");
        var body = Envelope(numberA,
        [
            Message(prefix + "-1", sender, "Primero"),
            Message(prefix + "-2", sender, "Segundo"),
            Message(prefix + "-3", sender, "Tercero"),
        ]);

        lookupProbe.Reset();
        using var response = await SendSignedAsync(client, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Una lectura para saber qué cuenta bloquear y otra con los locks tomados, por si la cuenta se borró mientras tanto.
        Assert.Equal(2, lookupProbe.FindMethodCalls);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.Set<WhatsAppMessage>().AsNoTracking()
            .Where(message => message.Wamid.StartsWith(prefix))
            .ToArrayAsync(Ct);
        Assert.Equal(3, saved.Length);
        Assert.All(saved, message =>
        {
            Assert.Equal(ownerUserId, message.OriginalUserId);
            Assert.Equal(ownerMethodId, message.OriginalMethodId);
        });
    }

    [Fact]
    public async Task A_timed_out_phone_lock_returns_503_and_replaying_the_webhook_stores_the_message_once()
    {
        await using var app = Host();
        var (number, _) = await StageTwoOrganizationNumbersAsync(app);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var (userId, methodId) = await CreateVerifiedPhoneOwnerAsync(app, phone);
        var id = $"wamid.retry.{Guid.NewGuid():N}";
        var body = Envelope(number, [Message(id, phone, "Reintento")]);
        using var client = AnonymousClient(app);
        await using var blocker = app.Services.CreateAsyncScope();
        var services = blocker.ServiceProvider;
        await using var inspection = app.Services.CreateAsyncScope();
        var db = inspection.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = db.Set<WhatsAppMessage>().AsNoTracking().Where(row => row.Wamid == id);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetRequiredService<IExternalLoginLock>().LockPhoneAsync(PhoneNumber.Create(phone).Value, ct);
            using var blocked = await SendSignedAsync(client, body);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
            Assert.False(await stored.AnyAsync(ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var replay = await SendSignedAsync(client, body);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        }
        var message = await stored.SingleAsync(Ct);
        Assert.Equal(userId, message.OriginalUserId);
        Assert.Equal(methodId, message.OriginalMethodId);
        Assert.Equal(message.ContactId, (await db.Set<WhatsAppContact>().SingleAsync(row => row.WaId == phone, Ct)).Id);
    }

    private WebApplicationFactory<Program> Host(LookupProbe? probe = null) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("WhatsApp:PhoneNumberId", "fixture-platform-number");
        builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
        builder.UseSetting("WhatsApp:AppSecret", Secret);
        builder.UseSetting("WhatsApp:VerifyToken", "fixture-verify");
        builder.UseSetting("WhatsApp:AppId", "app-fixture");
        builder.UseSetting("WhatsApp:EmbeddedSignupConfigId", "config-fixture");
        builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppInboundConsumer>();
            services.RemoveAll<IWhatsAppGraphClient>();
            services.AddSingleton<IWhatsAppGraphClient>(new FakeGraph());
            services.RemoveAll<IWhatsAppTemplateClient>();
            services.AddSingleton<IWhatsAppTemplateClient>(new FakeTemplates());
            if (probe is not null)
            {
                var descriptor = services.Last(item => item.ServiceType == typeof(IUserLookup));
                services.Replace(ServiceDescriptor.Scoped<IUserLookup>(provider => new CountingUserLookup(
                    (IUserLookup)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!), probe)));
            }
        });
    });

    private async Task<(string NumberA, string NumberB)> StageTwoOrganizationNumbersAsync(
        WebApplicationFactory<Program> app)
    {
        using var platform = AnonymousClient(app);
        var operatorAccount = await AccountJourney.RegisterAsync(app, platform, Ct);
        await PlatformOperators.GrantAsync(app.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        var numberA = await ConnectOrganizationNumberAsync(app, platform, "OrgA");
        var numberB = await ConnectOrganizationNumberAsync(app, platform, "OrgB");
        return (numberA, numberB);
    }

    private async Task<string> ConnectOrganizationNumberAsync(WebApplicationFactory<Program> app, HttpClient platform,
        string label)
    {
        using var ownerClient = AnonymousClient(app);
        var owner = await AccountJourney.RegisterAsync(app, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(
            factory, owner, $"{label} {Guid.NewGuid():N}"[..24], Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);

        using (var enable = await platform.PutAsJsonAsync(
            $"/api/platform/tenants/{tenantId:D}/features/{WhatsAppFeature.Key}",
            new { enabled = true, source = "Manual", version = 0u, reason = "Habilitar concurrencia webhook" }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        }

        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-" + numberId;
        using var connected = await WhatsAppAttentionJourney.PostAsync(ownerClient, "/api/organization/whatsapp/numbers",
            new { code = "signup-" + numberId, phoneNumberId = numberId, wabaId, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        return numberId;
    }

    private static async Task<(Guid UserId, Guid MethodId)> CreateVerifiedPhoneOwnerAsync(
        WebApplicationFactory<Program> app, string e164Phone)
    {
        Guid ownerId = Guid.Empty;
        Guid methodId = Guid.Empty;
        await using var scope = app.Services.CreateAsyncScope();
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            ownerId = (await scope.ServiceProvider.GetRequiredService<IUserRepository>()
                .CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreatePhone(ownerId, PhoneNumber.Create(e164Phone).Value);
            method.Verify(scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            methodId = method.Id;
            scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (ownerId, methodId);
    }

    private static HttpClient AnonymousClient(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static object Message(string wamid, string e164Sender, string text) => new
    {
        id = wamid,
        from = e164Sender.TrimStart('+'),
        timestamp = "1791400000",
        type = "text",
        text = new { body = text },
    };

    private static string Envelope(string phoneNumberId, object[] messages) => JsonSerializer.Serialize(new
    {
        @object = "whatsapp_business_account",
        entry = new[]
        {
            new
            {
                changes = new[]
                {
                    new
                    {
                        field = "messages",
                        value = new
                        {
                            metadata = new { phone_number_id = phoneNumberId },
                            messages,
                            statuses = Array.Empty<object>(),
                        },
                    },
                },
            },
        },
    });

    private static async Task<HttpResponseMessage> SendSignedAsync(HttpClient client, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/whatsapp")
        {
            Content = new ByteArrayContent(bytes),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Hub-Signature-256",
            "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), bytes)));
        return await client.SendAsync(request, Ct);
    }

    private sealed class LookupProbe
    {
        private int _findMethodCalls;
        internal int FindMethodCalls => Volatile.Read(ref _findMethodCalls);
        internal void IncrementFindMethod() => Interlocked.Increment(ref _findMethodCalls);
        internal void Reset() => Volatile.Write(ref _findMethodCalls, 0);
    }

    private sealed class CountingUserLookup(IUserLookup inner, LookupProbe probe) : IUserLookup
    {
        public Task<IReadOnlyList<Guid>> FindVerifiedUsersByEmailAsync(Email email, CancellationToken cancellationToken) =>
            inner.FindVerifiedUsersByEmailAsync(email, cancellationToken);

        public Task<Guid?> FindVerifiedUserIdAsync(LoginMethodType type, string value, CancellationToken cancellationToken) =>
            inner.FindVerifiedUserIdAsync(type, value, cancellationToken);

        public Task<IReadOnlyDictionary<string, Guid>> FindVerifiedUserIdsAsync(LoginMethodType type,
            IReadOnlyCollection<string> values, CancellationToken cancellationToken) =>
            inner.FindVerifiedUserIdsAsync(type, values, cancellationToken);

        public Task<LoginMethodLookup?> FindMethodAsync(LoginMethodType type, string value, CancellationToken cancellationToken)
        {
            probe.IncrementFindMethod();
            return inner.FindMethodAsync(type, value, cancellationToken);
        }

        public Task<IReadOnlyList<LoginMethodLookup>> FindPendingMethodsAsync(LoginMethodType type, string value,
            CancellationToken cancellationToken) =>
            inner.FindPendingMethodsAsync(type, value, cancellationToken);

        public Task<string?> FindDisplayNameAsync(Guid userId, CancellationToken cancellationToken) =>
            inner.FindDisplayNameAsync(userId, cancellationToken);
    }
}
