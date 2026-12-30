using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Pruebas de integración de publicación de WhatsApp Flows (E14, §6.4, §10, §14 y B6): <c>InFlight</c> commiteado antes de cada POST
/// hacia Meta, republicación ante una WABA nueva sin Flow (103), verificación sin repetir POST ante dudas o cortes, <c>Create</c> sin id
/// resuelto con «Salió», mapeo de <c>141006</c> a <c>WhatsApp.Flow.AccountUnavailable</c>, aislamiento RLS y migración <c>Up</c>/<c>Down</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFlowBindingsTests(ApiFactory factory)
{
    private const string FormsRoot = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leased_worker_closes_with_the_binding_already_verified_by_a_manual_check(bool manualPublished)
    {
        var flow = new FakeFlowClient();
        var (timed, clock) = await CreateTimedHostAsync(flow);
        using var host = timed;
        using var http = WhatsAppAttentionJourney.Client(host);
        var (tenantId, formId) = await ConnectedFormAsync(host, http);
        var publicationId = await PublishAsync(host.Services, http, formId);
        var url = $"{FormsRoot}/{formId}/publications/{publicationId}";
        var first = await http.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal("Unconfirmed", first.GetProperty("state").GetString());
        var binding = Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenantId, publicationId));
        var published = new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published, binding.FlowJsonHash);
        var failed = new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<WhatsAppFlowVerifyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.OnVerify = (_, _, _) => entered.TrySetResult() ? release.Task : Task.FromResult(manualPublished ? published : failed);
        clock.Advance(FormPublicationWork.InitialRetryDelay);
        var worker = host.Services.GetRequiredService<IFormPublicationRunner>().RunAsync(publicationId, Ct);
        try
        {
            await Task.WhenAny(entered.Task, worker).WaitAsync(Ct);
            Assert.True(entered.Task.IsCompletedSuccessfully);
            using var check = await PostIdempotentAsync(http, $"{url}/check", new { });
            Assert.Equal(HttpStatusCode.OK, check.StatusCode);
            Assert.Equal("Unconfirmed", (await ReadJsonAsync(check)).GetProperty("state").GetString());
        }
        finally
        {
            release.SetResult(manualPublished ? failed : published);
            await worker;
        }

        var final = await http.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal(manualPublished ? "Published" : "Failed", final.GetProperty("state").GetString());
        var stored = await ReadCommittedBindingAsync(host.Services, tenantId, binding.WabaId);
        Assert.Equal(manualPublished ? WhatsAppFlowBindingState.Published : WhatsAppFlowBindingState.Failed, stored.State);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var form = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<FormDefinitionState>()
            .AsNoTracking().SingleAsync(row => row.DefinitionId == formId, Ct);
        Assert.Equal(manualPublished ? binding.VersionId : (Guid?)null, form.ActiveVersionId);
    }

    [Fact]
    public async Task Failed_publication_keeps_another_accounts_uncertain_flow_for_verification_before_retirement()
    {
        var queue = new RetirementQueue();
        var failedPhone = WhatsAppAttentionJourney.NewNumberId();
        var flow = new FakeFlowClient
        {
            OnCheckPhones = (waba, _) => Task.FromResult(new WhatsAppFlowAccountCheckResult(
                waba == "waba-" + failedPhone ? WhatsAppFlowHttpOutcome.DefinitiveFailure : WhatsAppFlowHttpOutcome.Success)),
            OnPublish = (_, _) => Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Uncertain, [])),
        };
        using var host = CreateHost(new FakeGraph(), flow).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IMessageQueue>(_ => queue)));
        using var http = WhatsAppAttentionJourney.Client(host);
        var (tenantId, formId) = await ConnectedFormAsync(host, http);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(http, failedPhone, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var publicationId = await PublishAsync(host.Services, http, formId);
        var state = await http.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Failed", state.GetProperty("state").GetString());
        Assert.Equal(tenantId, Assert.Single(queue.Signals).TenantId);

        var rows = await ReadBindingsByPublicationAsync(host.Services, tenantId, publicationId);
        var refused = Assert.Single(rows, row => row.WabaId == "waba-" + failedPhone);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, refused.ErrorCode);
        var uncertain = Assert.Single(rows, row => row.Id != refused.Id);
        Assert.NotNull(uncertain.MetaFlowId);
        Assert.Equal(WhatsAppFlowPublicationStep.Publish, uncertain.Step);
        await AssertDiscardStateAsync(host.Services, tenantId, uncertain, discarded: true);

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var open = await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowBindingReader>().ListRetirementPageAsync(null, 10, Ct);
        Assert.Equal(uncertain.Id, Assert.Single(open).BindingId);
        Assert.True((await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowDeprecationService>().MarkRetiredAsync(tenantId, Ct)).IsSuccess);
        var marked = await ReadCommittedBindingAsync(host.Services, tenantId, uncertain.WabaId);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, marked.DeprecationState);
    }

    private async Task<(WebApplicationFactory<Program> Host, FakeTimeProvider Clock)> CreateTimedHostAsync(FakeFlowClient flow)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var now = TimeProvider.System.GetUtcNow().AddMinutes(2);
        var clock = new FakeTimeProvider(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero));
        var host = CreateHost(new FakeGraph(), flow).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        return (host, clock);
    }

    // Se procesa solo el aviso aceptado. La base de la suite puede tener reintentos listos de otra organización.
    private static async Task<Guid> PublishAsync(IServiceProvider services, HttpClient http, Guid formId, string? hash = null)
    {
        hash ??= (await CheckAsync(http, formId)).GetProperty("contentHash").GetString()!;
        using var accepted = await PostPublicationAsync(http, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var publicationId = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        await services.GetRequiredService<IFormPublicationRunner>().RunAsync(publicationId, Ct);
        return publicationId;
    }

    [Fact]
    public async Task Discard_rolls_back_with_its_signal_and_two_copies_close_an_uncertain_flow_once()
    {
        var queue = new RetirementQueue();
        var flow = new FakeFlowClient { OnPublish = (_, _) => Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Uncertain, [])) };
        using var host = CreateHost(new FakeGraph(), flow).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IMessageQueue>(_ => queue)));
        using var http = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, http, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(http, WhatsAppAttentionJourney.NewNumberId(), Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var formId = await CreatePublishableFormAsync(http, "Visita");
        var publicationId = await PublishAsync(host.Services, http, formId);
        var state = await http.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}/publications/{publicationId}", Ct);
        Assert.Equal("Unconfirmed", state.GetProperty("state").GetString());
        var binding = Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenantId, publicationId));
        var actor = new ExecutionActor(owner.UserId, Access.Business, tenantId, "es-AR", "UTC") { TenantKind = TenantKind.Business };
        async Task<Result<bool>> DiscardAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var access = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
            Assert.True(access.IsSuccess);
            using var entered = services.GetRequiredService<IExecutionActorScope>().Enter(access.Value);
            var discarded = await services.GetRequiredService<IFormPublicationService>().DiscardAsync(formId, publicationId, Ct);
            if (discarded.IsFailure) return discarded.Error;
            return Result.Success(true);
        }

        queue.Reject = true;
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(DiscardAsync);
        Assert.Equal("Signal rejected", failed.Message);
        await AssertDiscardStateAsync(host.Services, tenantId, binding, discarded: false);
        queue.Reject = false;
        var attempts = await Task.WhenAll(DiscardAsync(), DiscardAsync());
        Assert.Single(attempts, result => result.IsSuccess);
        Assert.Equal(FormPublicationErrors.NotDiscardableCode, Assert.Single(attempts, result => result.IsFailure).Error.Code);
        Assert.Equal(tenantId, Assert.Single(queue.Signals).TenantId);
        await AssertDiscardStateAsync(host.Services, tenantId, binding, discarded: true);

        // Una consulta que salió antes de descartar no puede reabrir el vínculo cuando llega tarde.
        await using var late = host.Services.CreateAsyncScope();
        using var tenant = late.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await late.ServiceProvider.GetRequiredService<IWhatsAppFlowPublicationService>().CompleteStepAsync(binding.Id,
            new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Uncertain), Ct);
        await AssertDiscardStateAsync(host.Services, tenantId, binding, discarded: true);
    }

    private static async Task AssertDiscardStateAsync(IServiceProvider root, Guid tenantId, WhatsAppFlowBindingRow original, bool discarded)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<WhatsAppFlowBinding>().AsNoTracking().SingleAsync(row => row.Id == original.Id, Ct);
        Assert.Equal(original.MetaFlowId, stored.MetaFlowId);
        Assert.Equal(discarded ? WhatsAppFlowBindingState.Failed : WhatsAppFlowBindingState.Uncertain, stored.State);
        Assert.Equal(discarded, stored.MayBePublishedInMeta);
        var retired = await services.GetRequiredService<IStructuredFormSource>().FilterRetiredAsync([stored.VersionId], Ct);
        Assert.Equal(discarded, retired.Contains(stored.VersionId));
    }

    private sealed class RetirementQueue : IMessageQueue
    {
        public bool Reject { get; set; }
        public ConcurrentQueue<CheckWhatsAppFlowDeprecation> Signals { get; } = new();

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            if (message is CheckWhatsAppFlowDeprecation signal)
            {
                if (Reject) throw new InvalidOperationException("Signal rejected");
                Signals.Enqueue(signal);
            }
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage => SendAsync(message, cancellationToken);
    }

    [Fact]
    public async Task Publishing_a_reply_form_leaves_another_organizations_due_verification_for_its_own_client()
    {
        var flow = new FakeFlowClient();
        var (timed, clock) = await CreateTimedHostAsync(flow);
        await using var host = timed;
        using var first = WhatsAppAttentionJourney.Client(host);
        var (tenant, form) = await ConnectedFormAsync(host, first);
        var pending = await PublishAsync(host.Services, first, form);
        var binding = Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenant, pending));
        Assert.Equal(WhatsAppFlowBindingState.Uncertain, binding.State);
        clock.Advance(FormPublicationWork.InitialRetryDelay + TimeSpan.FromSeconds(1));

        // Misma base y reloj, otro cliente de Flows que solo conoce sus propias cargas.
        await using var replies = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IWhatsAppFlowClient>(new WhatsAppFlowRepliesTests.PublishingFakeFlowClient()))));
        using var second = WhatsAppAttentionJourney.Client(replies);
        var (_, otherTenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, replies, second, Ct);
        await FormsTestData.EnableAsync(factory, otherTenant);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(second, WhatsAppAttentionJourney.NewNumberId(), Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var published = await WhatsAppFlowRepliesTests.CreateAndPublishRichFormAsync(second, replies.Services, otherTenant, null);
        Assert.NotEqual(Guid.Empty, published.VersionId);

        // El aviso original sigue disponible y solo su propio cliente vuelve a verificarlo.
        flow.OnVerify = (_, id, _) =>
        {
            Assert.Equal(binding.MetaFlowId, id);
            return Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure));
        };
        await host.Services.GetRequiredService<IFormPublicationRunner>().RunAsync(pending, Ct);
        Assert.Equal(WhatsAppFlowBindingState.Failed, Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenant, pending)).State);
    }

    [Fact]
    public async Task InFlight_is_committed_before_every_post_and_second_waba_enables_republish_under_decision_103()
    {
        var flowClient = new FakeFlowClient();
        var (timed, clock) = await CreateTimedHostAsync(flowClient);
        using var host = timed;

        // Otra organización espera una verificación. Su aviso ya venció al procesar el de esta prueba.
        using var earlier = WhatsAppAttentionJourney.Client(host);
        var (_, earlierForm) = await ConnectedFormAsync(host, earlier);
        var earlierId = await PublishAsync(host.Services, earlier, earlierForm);
        var earlierUrl = $"{FormsRoot}/{earlierForm}/publications/{earlierId}";
        Assert.Equal("Unconfirmed", (await earlier.GetFromJsonAsync<JsonElement>(earlierUrl, Ct)).GetProperty("state").GetString());
        clock.Advance(FormPublicationWork.InitialRetryDelay + TimeSpan.FromSeconds(1));
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phone1 = WhatsAppAttentionJourney.NewNumberId();
        using (var connected1 = await WhatsAppAttentionJourney.ConnectAsync(client, phone1, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected1.StatusCode);
        }

        var formId = await CreatePublishableFormAsync(client, "Orden de visita");

        // En cada POST (Create, Upload, Publish), abrimos un scope aparte a PostgreSQL y verificamos que InFlight ya está commiteado.
        var observedInFlightSteps = new ConcurrentQueue<(string WabaId, WhatsAppFlowPublicationStep Step, WhatsAppFlowBindingState State)>();
        var uploads = new ConcurrentDictionary<string, byte[]>();
        var nextMetaId = 770010;

        flowClient.OnCreate = async (wabaId, _, flowName) =>
        {
            Assert.Contains("Orden de visita · v", flowName, StringComparison.Ordinal);
            var row = await ReadCommittedBindingAsync(host.Services, tenantId, wabaId);
            observedInFlightSteps.Enqueue((wabaId, row.Step, row.State));
            var generatedId = Interlocked.Increment(ref nextMetaId).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, generatedId);
        };

        flowClient.OnUpload = async (metaFlowId, _, bytes) =>
        {
            Assert.True(uploads.TryAdd(metaFlowId, bytes));
            var wabaId = await FindWabaByMetaFlowIdAsync(host.Services, tenantId, metaFlowId);
            var row = await ReadCommittedBindingAsync(host.Services, tenantId, wabaId);
            observedInFlightSteps.Enqueue((wabaId, row.Step, row.State));
            return new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []);
        };

        flowClient.OnPublish = async (metaFlowId, _) =>
        {
            var wabaId = await FindWabaByMetaFlowIdAsync(host.Services, tenantId, metaFlowId);
            var row = await ReadCommittedBindingAsync(host.Services, tenantId, wabaId);
            observedInFlightSteps.Enqueue((wabaId, row.Step, row.State));
            return new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Success, []);
        };

        flowClient.OnVerify = (_, metaFlowId, _) =>
        {
            var sha = Convert.ToHexStringLower(SHA256.HashData(uploads[metaFlowId]));
            return Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published, AssetSha256: sha));
        };

        var check1 = await CheckAsync(client, formId);
        Assert.True(check1.GetProperty("canPublish").GetBoolean());
        Assert.True(check1.GetProperty("hasConnectedNumber").GetBoolean());
        Assert.False(check1.GetProperty("hasAccountWithoutFlow").GetBoolean());
        var hash1 = check1.GetProperty("contentHash").GetString()!;

        await PublishAsync(host.Services, client, formId, hash1);

        var stepsV1 = observedInFlightSteps.ToArray();
        Assert.Equal(3, stepsV1.Length);
        Assert.All(stepsV1, item => Assert.Equal(WhatsAppFlowBindingState.InFlight, item.State));
        Assert.Equal(
            [WhatsAppFlowPublicationStep.Create, WhatsAppFlowPublicationStep.Upload, WhatsAppFlowPublicationStep.Publish],
            stepsV1.Select(item => item.Step).ToArray());

        var bindingV1 = await ReadCommittedBindingAsync(host.Services, tenantId, "waba-" + phone1);
        Assert.Equal(WhatsAppFlowBindingState.Published, bindingV1.State);
        Assert.Equal("770011", bindingV1.MetaFlowId);
        Assert.Equal(WhatsAppFlowLimits.PrefillProfile, bindingV1.Profile);
        Assert.NotNull(bindingV1.PublishedAtUtc);

        // Con la única cuenta publicada, sin editar el borrador no hay nada para publicar.
        var checkSame = await CheckAsync(client, formId);
        Assert.False(checkSame.GetProperty("canPublish").GetBoolean());
        Assert.False(checkSame.GetProperty("hasAccountWithoutFlow").GetBoolean());

        // Decisión 103: conectar un segundo número en otra WABA prende hasAccountWithoutFlow y habilita publicar v2 en las dos cuentas.
        var phone2 = WhatsAppAttentionJourney.NewNumberId();
        using (var connected2 = await WhatsAppAttentionJourney.ConnectAsync(client, phone2, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected2.StatusCode);
        }

        var checkNewWaba = await CheckAsync(client, formId);
        Assert.True(checkNewWaba.GetProperty("canPublish").GetBoolean());
        Assert.True(checkNewWaba.GetProperty("hasAccountWithoutFlow").GetBoolean());
        Assert.Equal(2, checkNewWaba.GetProperty("nextVersionNumber").GetInt32());

        observedInFlightSteps.Clear();
        clock.Advance(TimeSpan.FromSeconds(1));
        var pub2Id = await PublishAsync(host.Services, client, formId, hash1);

        var bindingsV2 = await ReadBindingsByPublicationAsync(host.Services, tenantId, pub2Id);
        Assert.Equal(2, bindingsV2.Count);
        Assert.All(bindingsV2, row => Assert.Equal(WhatsAppFlowBindingState.Published, row.State));
        Assert.Equal(6, observedInFlightSteps.Count);

        var checkAfterBoth = await CheckAsync(client, formId);
        Assert.False(checkAfterBoth.GetProperty("hasAccountWithoutFlow").GetBoolean());
        Assert.False(checkAfterBoth.GetProperty("canPublish").GetBoolean());

        // El reintento ajeno sigue listo hasta que llega su propio aviso.
        flowClient.OnVerify = (_, _, _) => Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure));
        await host.Services.GetRequiredService<IFormPublicationRunner>().RunAsync(earlierId, Ct);
        Assert.Equal("Failed", (await earlier.GetFromJsonAsync<JsonElement>(earlierUrl, Ct)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Uncertain_publish_create_without_id_and_141006_never_repeat_posts_or_adopt_by_name()
    {
        var graph = new FakeGraph();
        var flowClient = new FakeFlowClient();
        using var host = CreateHost(graph, flowClient);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);

        var phone = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(client, phone, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        // 1. Publish incierto -> queda Unconfirmed/Uncertain; al consultar solo corre VerifyAsync y nunca repite POST.
        var formA = await CreatePublishableFormAsync(client, "Formulario A");
        var hashA = (await CheckAsync(client, formA)).GetProperty("contentHash").GetString()!;
        byte[]? uploadedA = null;
        var postCalls = 0;

        flowClient.OnCreate = (_, _, _) =>
        {
            Interlocked.Increment(ref postCalls);
            return Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, "880011"));
        };
        flowClient.OnUpload = (_, _, bytes) =>
        {
            Interlocked.Increment(ref postCalls);
            uploadedA = bytes;
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
        };
        flowClient.OnPublish = (_, _) =>
        {
            Interlocked.Increment(ref postCalls);
            return Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Uncertain, []));
        };
        flowClient.OnVerify = (_, _, _) =>
            Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain));

        var pubA = await PublishAsync(host.Services, client, formA, hashA);
        Assert.Equal(3, postCalls);

        var unconfirmed = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formA}/publications/{pubA}", Ct);
        Assert.Equal("Unconfirmed", unconfirmed.GetProperty("state").GetString());

        // Cualquier nuevo POST fallaría la prueba: consultar solo llama a VerifyAsync.
        flowClient.OnCreate = (_, _, _) => throw new InvalidOperationException("Must not repeat Create POST.");
        flowClient.OnUpload = (_, _, _) => throw new InvalidOperationException("Must not repeat Upload POST.");
        flowClient.OnPublish = (_, _) => throw new InvalidOperationException("Must not repeat Publish POST.");
        flowClient.OnVerify = (_, _, _) => Task.FromResult(new WhatsAppFlowVerifyResult(
            WhatsAppFlowHttpOutcome.Success,
            WhatsAppFlowRemoteStatus.Published,
            AssetSha256: Convert.ToHexStringLower(SHA256.HashData(uploadedA!))));

        using (var checkRes = await PostIdempotentAsync(client, $"{FormsRoot}/{formA}/publications/{pubA}/check", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
            Assert.Equal("Published", (await ReadJsonAsync(checkRes)).GetProperty("state").GetString());
        }
        Assert.Equal(3, postCalls);

        // 2. Create incierto sin id -> NeedsReview; no adopta por nombre y «Salió» marca el vínculo Published con MetaFlowId null.
        var formB = await CreatePublishableFormAsync(client, "Formulario B");
        var hashB = (await CheckAsync(client, formB)).GetProperty("contentHash").GetString()!;
        var createCallsB = 0;

        flowClient.OnCreate = (_, _, _) =>
        {
            Interlocked.Increment(ref createCallsB);
            return Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Uncertain));
        };
        flowClient.OnVerify = (_, _, _) => throw new InvalidOperationException("Must not call Verify without MetaFlowId.");

        var pubB = await PublishAsync(host.Services, client, formB, hashB);
        Assert.Equal(1, createCallsB);

        var review = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formB}/publications/{pubB}", Ct);
        Assert.Equal("NeedsReview", review.GetProperty("state").GetString());

        using (var resolved = await PostIdempotentAsync(client, $"{FormsRoot}/{formB}/publications/{pubB}/resolution", new { outcome = "Published" }))
        {
            Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
            Assert.Equal("Published", (await ReadJsonAsync(resolved)).GetProperty("state").GetString());
        }

        var resolvedBindings = await ReadBindingsByPublicationAsync(host.Services, tenantId, pubB);
        var resolvedBinding = Assert.Single(resolvedBindings);
        Assert.Equal(WhatsAppFlowBindingState.Published, resolvedBinding.State);
        Assert.Null(resolvedBinding.MetaFlowId);

        // 3. Error 141006 -> WhatsApp.Flow.AccountUnavailable definitivo.
        var formC = await CreatePublishableFormAsync(client, "Formulario C");
        var hashC = (await CheckAsync(client, formC)).GetProperty("contentHash").GetString()!;
        flowClient.OnCheckPhones = (_, _) => Task.FromResult(
            new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, WhatsAppErrors.FlowAccountUnavailableCode));

        var pubC = await PublishAsync(host.Services, client, formC, hashC);

        var failed = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formC}/publications/{pubC}", Ct);
        Assert.Equal("Failed", failed.GetProperty("state").GetString());
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, failed.GetProperty("errorCode").GetString());
        var failedBinding = Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenantId, pubC));
        Assert.Equal(WhatsAppFlowBindingState.Failed, failedBinding.State);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, failedBinding.ErrorCode);

        // 4. La lectura previa al Create queda en duda (5xx, 429 o plazo vencido): sin ningún POST no hay nada que revisar, termina
        // fallida y se puede volver a publicar.
        var formD = await CreatePublishableFormAsync(client, "Formulario D");
        var hashD = (await CheckAsync(client, formD)).GetProperty("contentHash").GetString()!;
        flowClient.OnCheckPhones = (_, _) => Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Uncertain));
        flowClient.OnCreate = (_, _, _) => throw new InvalidOperationException("Must not create after an uncertain account check.");

        var pubD = await PublishAsync(host.Services, client, formD, hashD);
        var failedD = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formD}/publications/{pubD}", Ct);
        Assert.Equal("Failed", failedD.GetProperty("state").GetString());
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, failedD.GetProperty("errorCode").GetString());
        Assert.Equal(WhatsAppFlowBindingState.Failed, Assert.Single(await ReadBindingsByPublicationAsync(host.Services, tenantId, pubD)).State);

        // 5. Una publicación «Sin confirmar» cuya cuenta ya no tiene un token legible: la consulta no puede decidir y pasa a revisión.
        var formE = await CreatePublishableFormAsync(client, "Formulario E");
        var hashE = (await CheckAsync(client, formE)).GetProperty("contentHash").GetString()!;
        flowClient.OnCheckPhones = (_, _) => Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));
        flowClient.OnCreate = (_, _, _) => Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, "880055"));
        flowClient.OnUpload = (_, _, _) => Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
        flowClient.OnPublish = (_, _) => Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Uncertain, []));
        flowClient.OnVerify = (_, _, _) => Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain));

        var pubE = await PublishAsync(host.Services, client, formE, hashE);
        Assert.Equal("Unconfirmed",
            (await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formE}/publications/{pubE}", Ct)).GetProperty("state").GetString());

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync($"""
                UPDATE identity."WhatsAppChannels" SET "EncryptedToken" = decode('00', 'hex') WHERE "OrganizationId" = {tenantId}
                """, Ct);
        }

        flowClient.OnVerify = (_, _, _) => throw new InvalidOperationException("Must not verify without a readable token.");
        using (var checkRes = await PostIdempotentAsync(client, $"{FormsRoot}/{formE}/publications/{pubE}/check", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
            Assert.Equal("NeedsReview", (await ReadJsonAsync(checkRes)).GetProperty("state").GetString());
        }
    }

    [Fact]
    public async Task Rls_isolates_flow_bindings_across_organizations_and_migration_roundtrips_with_data_guard()
    {
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var ownerA = await AccountJourney.RegisterAsync(isolated, client, Ct);
        var tenantA = await OrganizationJourney.StageAsync(isolated, ownerA, "Flows Org A " + Guid.NewGuid().ToString("N")[..8], Ct);
        var ownerB = await AccountJourney.RegisterAsync(isolated, client, Ct);
        var tenantB = await OrganizationJourney.StageAsync(isolated, ownerB, "Flows Org B " + Guid.NewGuid().ToString("N")[..8], Ct);

        var pubId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        Guid bindingId;

        await using (var scopeA = isolated.Services.CreateAsyncScope())
        {
            var sp = scopeA.ServiceProvider;
            using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantA);
            var repo = sp.GetRequiredService<IWhatsAppFlowBindingRepository>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var binding = WhatsAppFlowBinding.Create(
                pubId,
                versionId,
                "waba-rls-a",
                "Encuesta · v1 · 12345678",
                WhatsAppFlowLimits.Profile,
                new string('a', 64),
                """{"fields":[]}""",
                now);
            bindingId = binding.Id;
            await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                repo.Add(binding);
                return Task.FromResult(ArquitecturaBaseMultitenant.Domain.Results.Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Organización B no ve ni bloquea el vínculo de A.
        await using (var scopeB = isolated.Services.CreateAsyncScope())
        {
            var sp = scopeB.ServiceProvider;
            using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantB);
            Assert.Empty(await sp.GetRequiredService<IWhatsAppFlowBindingReader>().ListByPublicationAsync(pubId, Ct));
            await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                Assert.Null(await sp.GetRequiredService<IWhatsAppFlowBindingRepository>().GetForUpdateAsync(bindingId, ct));
                return ArquitecturaBaseMultitenant.Domain.Results.Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // Sin app.tenant_id con el rol de runtime (mt_app), RLS forzada devuelve 0 filas, e intentar cambiar TenantId falla por trigger.
        await using (var runtimeConn = new NpgsqlConnection(isolated.ConnectionString))
        {
            await runtimeConn.OpenAsync(Ct);
            await using var countCmd = new NpgsqlCommand("""SELECT count(*) FROM tenant."WhatsAppFlowBindings" """, runtimeConn);
            Assert.Equal(0L, await countCmd.ExecuteScalarAsync(Ct));

            await using var setTenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", runtimeConn);
            setTenant.Parameters.AddWithValue("tenant", tenantA.ToString());
            await setTenant.ExecuteNonQueryAsync(Ct);

            await using var mutateTenant = new NpgsqlCommand(
                """UPDATE tenant."WhatsAppFlowBindings" SET "TenantId" = @other WHERE "Id" = @id""", runtimeConn);
            mutateTenant.Parameters.AddWithValue("other", tenantB);
            mutateTenant.Parameters.AddWithValue("id", bindingId);
            await Assert.ThrowsAsync<PostgresException>(() => mutateTenant.ExecuteNonQueryAsync(Ct));
        }

        // Migración Up/Down: con una fila guardada, Down se niega antes de cualquier DDL y conserva la RLS forzada.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var adminDb = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = adminDb.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppFlowBindings", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = adminDb.GetService<IMigrator>();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("A WhatsApp Flow binding cannot be represented by the previous schema.", refused.MessageText);
        Assert.True(await IsRlsForcedAsync(isolated.AdminConnectionString));

        // Sin filas, Down baja limpio y Up vuelve a crear la tabla con RLS forzada, permisos y sin cambios pendientes del modelo.
        await using (var adminConn = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await adminConn.OpenAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", adminConn);
            enter.Parameters.AddWithValue("tenant", tenantA.ToString());
            await enter.ExecuteNonQueryAsync(Ct);
            await using var delete = new NpgsqlCommand("""DELETE FROM tenant."WhatsAppFlowBindings" WHERE "Id" = @id""", adminConn);
            delete.Parameters.AddWithValue("id", bindingId);
            Assert.Equal(1, await delete.ExecuteNonQueryAsync(Ct));
        }

        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));

        await migrator.MigrateAsync(current, Ct);
        Assert.Contains(current, await adminDb.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await IsRlsForcedAsync(isolated.AdminConnectionString));
        Assert.False(adminDb.Database.HasPendingModelChanges());
    }

    [Fact]
    public Task Switching_off_WhatsApp_keeps_employee_forms_in_the_app() => AssertAppOnlyAsync("disabled");

    [Fact]
    public Task Expired_trial_stops_flows_but_a_valid_subscription_restores_them() => AssertAppOnlyAsync("expired");

    [Fact]
    public Task Emergency_shutdown_overrides_an_active_WhatsApp_grant() => AssertAppOnlyAsync("emergency");

    [Fact]
    public Task Restricted_number_cannot_publish_flows() => AssertAppOnlyAsync("restricted");

    [Fact]
    public Task Number_needing_reconnection_cannot_publish_flows() => AssertAppOnlyAsync("reconnect");

    private async Task AssertAppOnlyAsync(string reason)
    {
        var flow = new FakeFlowClient();
        using var host = CreateHost(new FakeGraph(), flow);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (tenantId, formId) = await ConnectedFormAsync(host, client);
        var initial = await CheckAsync(client, formId);
        Assert.True(initial.GetProperty("hasConnectedNumber").GetBoolean());
        if (reason == "disabled") await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        else if (reason == "emergency")
            host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["FeatureManagement:whatsapp"] = "false";
        else await ChangeAvailabilityAsync(host.Services, tenantId, reason);

        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        Assert.False(detail.GetProperty("whatsAppConnected").GetBoolean());
        var check = await CheckAsync(client, formId);
        Assert.False(check.GetProperty("hasConnectedNumber").GetBoolean());
        Assert.True(check.GetProperty("appOnly").GetBoolean());
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        using var published = await PostPublicationAsync(client, formId, initial.GetProperty("contentHash").GetString()!);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal("Published", (await ReadJsonAsync(published)).GetProperty("state").GetString());

        if (reason == "expired")
        {
            await ChangeAvailabilityAsync(host.Services, tenantId, "subscription");
            var renewed = await CheckAsync(client, formId);
            Assert.True(renewed.GetProperty("hasConnectedNumber").GetBoolean());
            Assert.True(renewed.GetProperty("hasAccountWithoutFlow").GetBoolean());
        }
    }

    [Fact]
    public async Task Switching_off_one_organization_after_enqueue_skips_even_the_phone_check_and_keeps_the_other_working()
    {
        var calls = new ConcurrentQueue<string>();
        var flow = new FakeFlowClient
        {
            OnCheckPhones = (waba, _) =>
            {
                calls.Enqueue(waba);
                return Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));
            },
        };
        using var host = CreateHost(new FakeGraph(), flow);
        using var client = WhatsAppAttentionJourney.Client(host);
        using var other = WhatsAppAttentionJourney.Client(host);
        var (tenantId, formId) = await ConnectedFormAsync(host, client);
        var (_, otherForm) = await ConnectedFormAsync(host, other);
        var hash = (await CheckAsync(client, formId)).GetProperty("contentHash").GetString()!;
        using var accepted = await PostPublicationAsync(client, formId, hash);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
        await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        var runner = host.Services.GetRequiredService<IFormPublicationRunner>();
        await runner.RunAsync(id, Ct);
        Assert.Empty(calls);
        Assert.Empty(await ReadBindingsByPublicationAsync(host.Services, tenantId, id));

        var otherHash = (await CheckAsync(other, otherForm)).GetProperty("contentHash").GetString()!;
        using var control = await PostPublicationAsync(other, otherForm, otherHash);
        Assert.Equal(HttpStatusCode.Accepted, control.StatusCode);
        await runner.RunAsync((await ReadJsonAsync(control)).GetProperty("publicationId").GetGuid(), Ct);
        Assert.Single(calls);
        await ChangeAvailabilityAsync(host.Services, tenantId, "subscription");
        Assert.True((await CheckAsync(client, formId)).GetProperty("hasConnectedNumber").GetBoolean());
    }

    private async Task<(Guid Tenant, Guid Form)> ConnectedFormAsync(WebApplicationFactory<Program> host, HttpClient client)
    {
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await FormsTestData.EnableAsync(factory, tenant);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(client, WhatsAppAttentionJourney.NewNumberId(), Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        return (tenant, await CreatePublishableFormAsync(client, "Visita de empleado", "Employees"));
    }

    private static async Task ChangeAvailabilityAsync(IServiceProvider root, Guid tenantId, string reason)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            if (reason == "expired")
            {
                var grant = await db.TenantFeatures.SingleAsync(x => x.TenantId == tenantId && x.FeatureKey == WhatsAppFeature.Key, ct);
                Assert.True(grant.Update(true, TenantFeatureSource.Trial, now.AddDays(-1)).IsSuccess);
            }
            else if (reason == "subscription")
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(tenantId, WhatsAppFeature.Key, true, TenantFeatureSource.Subscription, null).Value);
            else
            {
                var number = await db.Set<WhatsAppChannel>().SingleAsync(x => x.OrganizationId == tenantId, ct);
                Assert.True(reason == "restricted" ? number.ApplyRestriction(true, null, now) : number.MarkReconnectRequired());
            }
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp availability fixture", now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private WebApplicationFactory<Program> CreateHost(FakeGraph graph, FakeFlowClient flowClient) =>
        WhatsAppAttentionJourney.Host(factory, graph).WithFakeCloud().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppFlowClient>();
                services.AddSingleton<IWhatsAppFlowClient>(flowClient);
            }));

    private static async Task<Guid> CreatePublishableFormAsync(HttpClient client, string name, string audience = "Both")
    {
        using var response = await PostIdempotentAsync(client, FormsRoot, new
        {
            name,
            audience,
            submitLabel = "Confirmar",
            questions = new object[]
            {
                new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                new { type = "Number", label = "Importe", required = false, decimals = 2 },
            },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> CheckAsync(HttpClient client, Guid formId)
    {
        using var response = await client.PostAsync($"{FormsRoot}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static Task<HttpResponseMessage> PostPublicationAsync(HttpClient client, Guid formId, string contentHash) =>
        PostIdempotentAsync(client, $"{FormsRoot}/{formId}/publications", new { contentHash });

    private static Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private static async Task<WhatsAppFlowBinding> ReadCommittedBindingAsync(IServiceProvider root, Guid tenantId, string wabaId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<WhatsAppFlowBinding>()
            .AsNoTracking()
            .OrderByDescending(row => row.CreatedAtUtc)
            .FirstAsync(row => row.WabaId == wabaId, Ct);
    }

    private static async Task<string> FindWabaByMetaFlowIdAsync(IServiceProvider root, Guid tenantId, string metaFlowId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<WhatsAppFlowBinding>()
            .AsNoTracking()
            .Where(row => row.MetaFlowId == metaFlowId)
            .Select(row => row.WabaId)
            .SingleAsync(Ct);
    }

    private static async Task<IReadOnlyList<WhatsAppFlowBindingRow>> ReadBindingsByPublicationAsync(
        IServiceProvider root,
        Guid tenantId,
        Guid publicationId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowBindingReader>().ListByPublicationAsync(publicationId, Ct);
    }

    private static async Task<bool> IsRlsForcedAsync(string adminConnectionString)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT c.relrowsecurity AND c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'tenant' AND c.relname = 'WhatsAppFlowBindings'
            """, connection);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    private sealed class FakeFlowClient : IWhatsAppFlowClient
    {
        public Func<string, string, Task<WhatsAppFlowAccountCheckResult>> OnCheckPhones { get; set; } =
            (_, _) => Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));

        public Func<string, string, string, Task<WhatsAppFlowCreateResult>> OnCreate { get; set; } =
            (_, _, _) => Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, WhatsAppAttentionJourney.NewNumberId()));

        public Func<string, string, byte[], Task<WhatsAppFlowUploadResult>> OnUpload { get; set; } =
            (_, _, _) => Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));

        public Func<string, string, Task<WhatsAppFlowPublishResult>> OnPublish { get; set; } =
            (_, _) => Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Success, []));

        public Func<string, string, string, Task<WhatsAppFlowVerifyResult>> OnVerify { get; set; } =
            (_, _, _) => Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain));

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            OnCheckPhones(wabaId, token);

        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct) =>
            OnCreate(wabaId, token, flowName);

        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct) =>
            OnUpload(metaFlowId, token, flowJsonUtf8);

        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            OnPublish(metaFlowId, token);

        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            OnVerify(wabaId, metaFlowId, token);

        public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Uncertain));

        public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationOutcome.Uncertain);

        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationCheck.Uncertain);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
