using System.Collections.Concurrent;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E17 (B9): la deprecación en fases. Una sesión vigente o una respuesta recibida a tiempo sin capturar la frena hasta el último
/// vencimiento; cada WABA usa el token de su propio número, y sin ninguno es un rechazo; rotar el token no cambia la identidad y lo
/// incierto se consulta antes de repetir; los Flows publicados de una publicación descartada (225) se retiran y un binding marcado ya
/// no se manda.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFlowDeprecationTests(ApiFactory factory)
{
    private static readonly DateTimeOffset Start = new(2045, 3, 10, 13, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_live_session_or_a_reply_received_in_time_holds_the_deprecation_until_the_last_expiry()
    {
        var env = await StageAsync("WA Deprecar sesiones");
        var channel = await env.ConnectAsync("token-a");
        var nowUtc = env.NowUtc;

        var live = await env.SeedBindingAsync(channel.WabaId, "880101");
        var queued = await env.SeedBindingAsync(channel.WabaId, "880102");
        var claimed = await env.SeedBindingAsync(channel.WabaId, "880103");
        var inUse = await env.SeedBindingAsync(channel.WabaId, "880104");
        env.Forms.Retired.UnionWith([live.VersionId, queued.VersionId, claimed.VersionId]);

        var liveExpiresAtUtc = nowUtc.AddHours(2);
        await env.SeedSessionAsync(channel, live, nowUtc.AddHours(-1), liveExpiresAtUtc);
        var queuedSession = await env.SeedSessionAsync(channel, queued, nowUtc.AddHours(-3), nowUtc.AddHours(-1));
        var replyId = await env.SeedQueuedReplyAsync(channel, queuedSession.Phone, occurredAtUtc: nowUtc.AddHours(-1).AddMinutes(-2));
        await env.SeedSessionAsync(channel, claimed, nowUtc.AddHours(-3), nowUtc.AddHours(-1), attachResponse: true);

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var marked = await env.ReadBindingAsync(live.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, marked.DeprecationState);
        var stillInUse = await env.ReadBindingAsync(inUse.Id);
        Assert.Null(stillInUse.DeprecationState);
        Assert.Equal(nowUtc.AddMinutes(15), stillInUse.DeprecationNextCheckAtUtc);

        // Ninguno de los tres se reserva: cada uno queda para su último vencimiento, o 5 minutos si ese ya pasó y falta capturar.
        Assert.Null((await env.RunAsync(service => service.ReserveAsync(Ct))).Value);
        Assert.Equal(liveExpiresAtUtc, (await env.ReadBindingAsync(live.Id)).DeprecationNextCheckAtUtc);
        Assert.Equal(nowUtc.AddMinutes(5), (await env.ReadBindingAsync(queued.Id)).DeprecationNextCheckAtUtc);
        Assert.Equal(nowUtc.AddMinutes(5), (await env.ReadBindingAsync(claimed.Id)).DeprecationNextCheckAtUtc);
        Assert.False((await env.ReadBindingAsync(live.Id)).DeprecationInFlight);
        Assert.Empty(env.Meta.Deprecations);

        // La respuesta en cola se procesa: ese binding queda libre, y los otros dos siguen esperando.
        await env.ProcessReplyAsync(replyId);
        env.Clock.Advance(TimeSpan.FromMinutes(6));
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        Assert.Equal(queued.Id, work.BindingId);
        Assert.False(work.CheckFirst);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        Assert.Null((await env.RunAsync(service => service.ReserveAsync(Ct))).Value);

        // Al vencer la sesión vigente, se depreca con su turno.
        env.Clock.SetUtcNow(new DateTimeOffset(liveExpiresAtUtc.AddMinutes(1)));
        var liveWork = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(liveWork);
        Assert.Equal(live.Id, liveWork.BindingId);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(liveWork, Ct))).IsSuccess);

        var deprecated = await env.ReadBindingAsync(live.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.NotNull(deprecated.DeprecatedAtUtc);
        Assert.Null(deprecated.DeprecationNextCheckAtUtc);
        Assert.Equal([queued.MetaFlowId, live.MetaFlowId], env.Meta.Deprecations.Select(call => call.MetaFlowId));
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, (await env.ReadBindingAsync(claimed.Id)).DeprecationState);
    }

    [Fact]
    public async Task Each_account_uses_its_own_number_token_and_without_one_the_attempt_is_a_rejection()
    {
        var env = await StageAsync("WA Deprecar cuentas");
        var accountA = await env.ConnectAsync("token-a");
        var accountB = await env.ConnectAsync("token-b");
        var versionId = Guid.NewGuid();
        var publicationId = Guid.NewGuid();
        var bindingA = await env.SeedBindingAsync(accountA.WabaId, "770001", versionId, publicationId);
        var bindingB = await env.SeedBindingAsync(accountB.WabaId, "770002", versionId, publicationId);
        var orphan = await env.SeedBindingAsync("waba-sin-numero-" + Guid.NewGuid().ToString("N")[..6], "770003", versionId, publicationId);
        env.Forms.Retired.Add(versionId);

        // Una sesión vigente en la WABA A no frena el Flow de la WABA B.
        await env.SeedSessionAsync(accountA, bindingA, env.NowUtc.AddMinutes(-5), env.NowUtc.AddHours(1));

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var works = new List<WhatsAppFlowDeprecationWork>();
        while ((await env.RunAsync(service => service.ReserveAsync(Ct))).Value is { } work)
        {
            works.Add(work);
            Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        }

        Assert.Equal(new[] { bindingB.Id, orphan.Id }.Order(), works.Select(work => work.BindingId).Order());
        var call = Assert.Single(env.Meta.Deprecations);
        Assert.Equal((accountB.WabaId, bindingB.MetaFlowId, "token-b"), (call.WabaId, call.MetaFlowId, call.Token));

        var rejected = await env.ReadBindingAsync(orphan.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, rejected.DeprecationState);
        Assert.Equal(1, rejected.DeprecationFailureCount);
        Assert.Equal(env.Clock.GetUtcNow().UtcDateTime.AddMinutes(5), rejected.DeprecationNextCheckAtUtc);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(bindingB.Id)).DeprecationState);
        Assert.Equal(env.NowUtc.AddHours(1), (await env.ReadBindingAsync(bindingA.Id)).DeprecationNextCheckAtUtc);
    }

    [Fact]
    public async Task Rotating_the_token_keeps_the_identity_and_an_uncertain_turn_is_checked_before_repeating()
    {
        var env = await StageAsync("WA Deprecar rotar");
        var channel = await env.ConnectAsync("token-viejo");
        var binding = await env.SeedBindingAsync(channel.WabaId, "660001");
        env.Forms.Retired.Add(binding.VersionId);
        env.Meta.DeprecateOutcome = WhatsAppFlowDeprecationOutcome.Uncertain;

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        var first = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(first);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(first, Ct))).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, (await env.ReadBindingAsync(binding.Id)).DeprecationState);

        // Se rota el token en el medio de un turno: el turno vale igual, porque el token no entra en su identidad.
        env.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(second);
        Assert.True(second.CheckFirst);
        Assert.Equal((first.MetaFlowId, first.FlowName, first.WabaId), (second.MetaFlowId, second.FlowName, second.WabaId));
        await env.RotateTokenAsync(channel, "token-nuevo");
        env.Meta.CheckResult = WhatsAppFlowDeprecationCheck.Deprecated;
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(second, Ct))).IsSuccess);

        var check = Assert.Single(env.Meta.Checks);
        Assert.Equal((channel.WabaId, binding.MetaFlowId, binding.FlowName, "token-nuevo"), (check.WabaId, check.MetaFlowId, check.FlowName, check.Token));
        Assert.Equal("token-viejo", Assert.Single(env.Meta.Deprecations).Token);
        var deprecated = await env.ReadBindingAsync(binding.Id);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, deprecated.DeprecationState);
        Assert.Equal(0, deprecated.DeprecationFailureCount);

        // El primer turno ya no escribe nada.
        var stale = await env.RunAsync(service => service.CompleteAsync(first, WhatsAppFlowDeprecationOutcome.Rejected, Ct));
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, stale.Error.Code);
    }

    [Fact]
    public async Task The_published_flows_of_a_discarded_publication_are_retired_and_a_marked_binding_is_no_longer_sent()
    {
        var env = await StageAsync("WA Deprecar descartada");
        var accountA = await env.ConnectAsync("token-a");
        var accountB = await env.ConnectAsync("token-b");
        var versionId = Guid.NewGuid();
        var publicationId = Guid.NewGuid();
        var published = await env.SeedBindingAsync(accountA.WabaId, "550001", versionId, publicationId);
        var unconfirmed = await env.SeedBindingAsync(accountB.WabaId, "550002", versionId, publicationId, publish: false);

        // «Descartar esta publicación» (225): lo que no salió queda fallido, y lo publicado queda publicado en Meta.
        Assert.True((await env.RunAsync(service => service.ResolveAsync(publicationId, published: false, Ct))).IsSuccess);
        env.Forms.Retired.Add(versionId);

        Assert.True((await env.RunAsync(service => service.MarkRetiredAsync(Ct))).IsSuccess);
        Assert.Null(await env.FindSendableBindingAsync(versionId, accountA.WabaId));
        var work = (await env.RunAsync(service => service.ReserveAsync(Ct))).Value;
        Assert.NotNull(work);
        Assert.True((await env.RunAsync(service => service.DeprecateAsync(work, Ct))).IsSuccess);
        Assert.Null((await env.RunAsync(service => service.ReserveAsync(Ct))).Value);

        Assert.Equal(published.MetaFlowId, Assert.Single(env.Meta.Deprecations).MetaFlowId);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, (await env.ReadBindingAsync(published.Id)).DeprecationState);
        var failed = await env.ReadBindingAsync(unconfirmed.Id);
        Assert.Equal(WhatsAppFlowBindingState.Failed, failed.State);
        Assert.Null(failed.DeprecationState);
    }

    private async Task<DeprecationEnvironment> StageAsync(string organizationName)
    {
        var clock = new FakeTimeProvider(Start);
        var forms = new FakeFormSource();
        var meta = new FakeFlowClient();
        var host = WhatsAppPrivacyFixture.Host(factory, clock).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredFormSource>();
            services.AddScoped<IStructuredFormSource>(_ => forms);
            services.RemoveAll<IWhatsAppFlowClient>();
            services.AddSingleton<IWhatsAppFlowClient>(meta);
        }));

        Guid ownerId = Guid.Empty;
        await WhatsAppPrivacyFixture.TransactionAsync(host.Services, async (services, ct) =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync("Dueña deprecación", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
        }, Ct);
        var owner = new AccountJourney(ownerId, Email.Create("wa-dep-" + Guid.NewGuid().ToString("N")[..6] + "@example.test").Value);
        var organizationId = await OrganizationJourney.StageAsync(factory, owner, organizationName, Ct);
        return new DeprecationEnvironment(host, clock, forms, meta, organizationId, ownerId);
    }

    private sealed record SeededSession(Guid Id, PhoneNumber Phone);

    private sealed class DeprecationEnvironment(
        WebApplicationFactory<Program> host,
        FakeTimeProvider clock,
        FakeFormSource forms,
        FakeFlowClient meta,
        Guid organizationId,
        Guid ownerId)
    {
        public FakeTimeProvider Clock => clock;
        public FakeFormSource Forms => forms;
        public FakeFlowClient Meta => meta;
        public DateTime NowUtc { get; } = Start.UtcDateTime;

        public async Task<WhatsAppChannel> ConnectAsync(string token)
        {
            var phoneId = WhatsAppAttentionJourney.NewNumberId();
            var channel = WhatsAppChannel.Connect(organizationId, null, phoneId, "waba-" + phoneId,
                PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Org Deprecar", false, true, WhatsAppChannelSource.Signup,
                "America/Argentina/Buenos_Aires", NowUtc.AddDays(-1));
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
            {
                channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, token), null);
                services.GetRequiredService<ISecurityEventRepository>().Add(
                    SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, organizationId, "Test channel", NowUtc.AddDays(-1)));
                services.GetRequiredService<ApplicationDbContext>().Add(channel);
                return Task.CompletedTask;
            }, Ct);
            return channel;
        }

        public async Task RotateTokenAsync(WhatsAppChannel channel, string token)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            var encrypted = scope.ServiceProvider.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, token);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppChannels" SET "EncryptedToken" = {encrypted} WHERE "Id" = {channel.Id}
                """, Ct);
        }

        public Task<WhatsAppFlowBinding> SeedBindingAsync(string wabaId, string metaFlowId, Guid? versionId = null,
            Guid? publicationId = null, bool publish = true) =>
            InTenantAsync(db =>
            {
                var binding = WhatsAppFlowBinding.Create(publicationId ?? Guid.NewGuid(), versionId ?? Guid.NewGuid(), wabaId,
                    "Visita · v1 · " + metaFlowId, WhatsAppFlowLimits.Profile, NewHex64(), "[]", NowUtc.AddDays(-1));
                // El id de Meta es único en toda la base: cada corrida le suma un sufijo propio.
                binding.RecordMetaFlowId(metaFlowId + Random.Shared.Next(100_000, 999_999), NowUtc.AddDays(-1));
                if (publish) binding.MarkPublished(NowUtc.AddDays(-1));
                else binding.MarkUncertain(WhatsAppFlowPublicationStep.Publish, null, NowUtc.AddDays(-1));
                db.Add(binding);
                return binding;
            });

        public Task<SeededSession> SeedSessionAsync(WhatsAppChannel channel, WhatsAppFlowBinding binding, DateTime sentAtUtc,
            DateTime expiresAtUtc, bool attachResponse = false) =>
            InTenantAsync(db =>
            {
                var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
                var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
                var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, sentAtUtc);
                var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, ownerId, binding.VersionId, 1, binding.Id,
                    "Visita", "es-AR", NewHex64(), sentAtUtc, expiresAtUtc, null, null);
                if (attachResponse) session.AttachResponse(Guid.NewGuid());
                db.AddRange(customer, chat, session);
                return new SeededSession(session.Id, phone);
            });

        public async Task<Guid> SeedQueuedReplyAsync(WhatsAppChannel channel, PhoneNumber phone, DateTime occurredAtUtc)
        {
            var messageId = Guid.Empty;
            await WhatsAppPrivacyFixture.TransactionAsync(host.Services, (services, _) =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var contact = WhatsAppContact.Create(phone, occurredAtUtc);
                var message = WhatsAppMessage.Create(channel.PhoneNumberId, "wamid.dep." + Guid.NewGuid().ToString("N"),
                    WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Interactive,
                    WhatsAppMessageStatus.Pending, occurredAtUtc, occurredAtUtc, contact.Id, channelId: channel.Id,
                    protectedFlowResponse: "protected-nfm-queued");
                db.Set<WhatsAppContact>().Add(contact);
                db.Set<WhatsAppMessage>().Add(message);
                messageId = message.Id;
                return Task.CompletedTask;
            }, Ct);
            return messageId;
        }

        public async Task ProcessReplyAsync(Guid messageId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppMessages" SET "ProcessedAtUtc" = {NowUtc} WHERE "Id" = {messageId}
                """, Ct);
        }

        public async Task<T> RunAsync<T>(Func<IWhatsAppFlowDeprecationService, Task<T>> action)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await action(scope.ServiceProvider.GetRequiredService<IWhatsAppFlowDeprecationService>());
        }

        public async Task<Result> RunAsync(Func<IWhatsAppFlowPublicationService, Task<Result>> action)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await action(scope.ServiceProvider.GetRequiredService<IWhatsAppFlowPublicationService>());
        }

        public async Task<WhatsAppFlowBinding> ReadBindingAsync(Guid bindingId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().AsNoTracking()
                .SingleAsync(row => row.Id == bindingId, Ct);
        }

        public async Task<WhatsAppFlowBindingRow?> FindSendableBindingAsync(Guid versionId, string wabaId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            WhatsAppFlowBindingRow? row = null;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                row = await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowBindingReader>().FindPublishedAsync(versionId, wabaId, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            return row;
        }

        private async Task<T> InTenantAsync<T>(Func<ApplicationDbContext, T> seed)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            T value = default!;
            var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                value = seed(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess);
            return value;
        }
    }

    private static string NewHex64() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private sealed class FakeFormSource : IStructuredFormSource
    {
        public HashSet<Guid> Retired { get; } = [];

        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(true);

        public Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. versionIds.Where(Retired.Contains)]);
    }

    private sealed record MetaCall(string WabaId, string MetaFlowId, string FlowName, string Token);

    private sealed class FakeFlowClient : IWhatsAppFlowClient
    {
        private readonly ConcurrentQueue<MetaCall> deprecations = new();
        private readonly ConcurrentQueue<MetaCall> checks = new();

        public WhatsAppFlowDeprecationOutcome DeprecateOutcome { get; set; } = WhatsAppFlowDeprecationOutcome.Deprecated;
        public WhatsAppFlowDeprecationCheck CheckResult { get; set; } = WhatsAppFlowDeprecationCheck.Uncertain;
        public IReadOnlyList<MetaCall> Deprecations => [.. deprecations];
        public IReadOnlyList<MetaCall> Checks => [.. checks];

        public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct)
        {
            deprecations.Enqueue(new MetaCall(wabaId, metaFlowId, flowName, token));
            return Task.FromResult(DeprecateOutcome);
        }

        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct)
        {
            checks.Enqueue(new MetaCall(wabaId, metaFlowId, flowName, token));
            return Task.FromResult(CheckResult);
        }

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
