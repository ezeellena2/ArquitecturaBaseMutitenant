using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ManualJobsGroup.Name)]
public sealed class AssistantAudioTests(ManualJobsFixture fixture)
{
    private const string Route = "/api/organization/assistant/audio";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_recording_uses_one_private_file_and_one_transcription_across_retries()
    {
        var speech = new Speech();
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("Speech:OpenAI:ApiKey", "simulated-only")
            .ConfigureTestServices(services => services.AddSingleton<IAssistantSpeechClient>(speech)));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(fixture.Factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(host, account, "Audio de Inicio", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        await AssistantTestData.EnableAsync(fixture.Factory, organization);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");

        var requestId = Guid.NewGuid();
        var bytes = Webm(1);
        using (var invalid = await UploadAsync(owner, Guid.NewGuid(), [1, 2, 3]))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var accepted = await UploadAsync(owner, requestId, bytes))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        using (var duplicate = await UploadAsync(owner, requestId, bytes))
            Assert.Equal(HttpStatusCode.Accepted, duplicate.StatusCode);
        using (var conflict = await UploadAsync(owner, requestId, Webm(2)))
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        await using var org = host.Services.CreateAsyncScope();
        var services = org.ServiceProvider;
        var definition = services.GetRequiredService<QueuedMessageCatalog>().GetRequired(typeof(TranscribeAssistantAudio));
        Assert.True(definition.ResolvesTenantKind);
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization, TenantKind.Business);
        var worker = services.GetRequiredService<IQueuedMessageConsumer<TranscribeAssistantAudio>>();
        var message = new TranscribeAssistantAudio(organization, requestId);
        var operation = await services.GetRequiredService<ApplicationDbContext>().Set<AssistantAudio>().AsNoTracking()
            .Where(item => item.RequestId == requestId).Select(item => item.Id).SingleAsync(Ct);
        await using (var held = await services.GetRequiredService<IExclusiveSlots>().TryTakeAsync("assistant-audio-speech", operation, Ct))
        {
            Assert.NotNull(held);
            await Assert.ThrowsAsync<InvalidOperationException>(() => worker.ConsumeAsync(message, Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => worker.GiveUpAsync(message, Ct));
            Assert.Equal(0, speech.Calls);
        }
        // La copia suplente recibe el aviso recién al vencer la reserva completa del transporte.
        var afterCrash = new FakeTimeProvider(services.GetRequiredService<TimeProvider>().GetUtcNow()
            + definition.EffectiveExecutionTimeout + TimeSpan.FromSeconds(1));
        await using var replica = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(collection =>
            collection.AddSingleton<TimeProvider>(afterCrash)));
        await ExpiredDispatch.DeliverAsync(fixture.Factory, replica.Services, message, Ct);
        Assert.Equal(1, speech.Calls);
        Assert.True((await worker.ConsumeAsync(message, Ct)).IsSuccess);
        await ExpiredDispatch.DeliverAsync(fixture.Factory, host.Services, message, Ct);
        Assert.Equal(1, speech.Calls);

        var payload = await owner.GetFromJsonAsync<JsonElement>($"{Route}/{requestId:D}", Ct);
        Assert.Equal("Ready", payload.GetProperty("state").GetString());
        Assert.Equal(Speech.Transcript, payload.GetProperty("transcript").GetString());

        using var audio = await owner.GetAsync($"{Route}/{requestId:D}/file", Ct);
        Assert.Equal(HttpStatusCode.OK, audio.StatusCode);
        Assert.Equal(FileMediaTypes.AudioWebm, audio.Content.Headers.ContentType?.MediaType);
        Assert.True(audio.Headers.CacheControl?.NoStore);
        Assert.Contains("nosniff", audio.Headers.GetValues("X-Content-Type-Options"));
        var returned = await audio.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(bytes, returned);

        var db = services.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<AssistantAudio>().AsNoTracking().SingleAsync(row => row.RequestId == requestId, Ct);
        Assert.True(await db.Set<StoredFile>().AnyAsync(file => file.Id == stored.FileId && file.Use == AssistantAudio.FileUse, Ct));
        var encrypted = await db.Database.SqlQuery<byte[]>($"""SELECT "Transcript" AS "Value" FROM tenant."AssistantAudios" WHERE "Id" = {stored.Id}""").SingleAsync(Ct);
        Assert.DoesNotContain(Speech.Transcript, System.Text.Encoding.UTF8.GetString(encrypted), StringComparison.Ordinal);
        Assert.Equal(1, await db.Set<AssistantFinancialCall>().CountAsync(call => call.OperationId == stored.Id, Ct));

        var interrupted = Guid.NewGuid();
        using var pending = await UploadAsync(owner, interrupted, Webm(3));
        Assert.Equal(HttpStatusCode.Accepted, pending.StatusCode);
        var row = await db.Set<AssistantAudio>().AsNoTracking().SingleAsync(item => item.RequestId == interrupted, Ct);
        Assert.NotNull((await services.GetRequiredService<IAssistantAudioAttemptService>().BeginAsync(row, Ct)).Value);
        var lost = new TranscribeAssistantAudio(organization, interrupted);
        await ExpiredDispatch.DeliverAsync(fixture.Factory, host.Services, lost, Ct);
        Assert.True((await worker.ConsumeAsync(lost, Ct)).IsSuccess);
        var failed = await owner.GetFromJsonAsync<JsonElement>($"{Route}/{interrupted:D}", Ct);
        Assert.Equal("Failed", failed.GetProperty("state").GetString());
        Assert.Equal(1, speech.Calls);
        Assert.Equal(1, await db.Set<AssistantFinancialCall>().CountAsync(call => call.OperationId == row.Id, Ct));
    }

    [Fact]
    public async Task An_unreadable_transcription_key_closes_the_attempt_and_returns_its_reservation()
    {
        // El cliente real con una clave guardada que no se abre: falla antes de armar el pedido, así que nada sale a la red.
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("Speech:OpenAI:ApiKey", "simulated-only")
            .ConfigureTestServices(services => services.AddScoped<IAssistantOperationsReader, UnreadableSpeechKey>()));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(fixture.Factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(host, account, "Audio sin clave", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        await AssistantTestData.EnableAsync(fixture.Factory, organization);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");
        var requestId = Guid.NewGuid();
        using (var accepted = await UploadAsync(owner, requestId, Webm(9)))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization, TenantKind.Business);
        var worker = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TranscribeAssistantAudio>>();
        Assert.True((await worker.ConsumeAsync(new(organization, requestId), Ct)).IsSuccess);

        var closed = await owner.GetFromJsonAsync<JsonElement>($"{Route}/{requestId:D}", Ct);
        Assert.Equal("Failed", closed.GetProperty("state").GetString());
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = await db.Set<AssistantAudio>().AsNoTracking().Where(row => row.RequestId == requestId).Select(row => row.Id).SingleAsync(Ct);
        var operation = await db.Set<AssistantFinancialOperation>().AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        Assert.Equal(AssistantFinancialState.Completed, operation.State);
        var call = await db.Set<AssistantFinancialCall>().AsNoTracking().SingleAsync(row => row.OperationId == id, Ct);
        Assert.True(call.IsFinal);
        Assert.Equal(0m, call.Cost.Amount);
    }

    private sealed class UnreadableSpeechKey : IAssistantOperationsReader
    {
        public Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct) => Task.FromResult(new AssistantOperationsResponse { HasSpeechKey = true });
        public Task<string?> ReadSpeechKeyAsync(CancellationToken ct) => throw new CryptographicException("isolated");
        public Task<bool> IsSpeechKeyUnreadableAsync(CancellationToken ct) => Task.FromResult(true);
        public void Invalidate() { }
    }

    internal static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid requestId, byte[] data)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(requestId.ToString("D")), "requestId");
        var bytes = new ByteArrayContent(data);
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(bytes, "file", "grabacion.bin");
        using var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    internal static byte[] Webm(byte value) => [0x1a, 0x45, 0xdf, 0xa3, 0x87, 0x42, 0x82, 0x84, (byte)'w', (byte)'e', (byte)'b', (byte)'m', value];

    internal sealed class Speech : IAssistantSpeechClient
    {
        internal const string Transcript = "Revisá el pedido de hoy.";
        private int calls;
        internal int Calls => calls;
        public bool CanTranscribe(string mediaType) => mediaType == FileMediaTypes.AudioWebm;

        public Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new AssistantChannelProviderResponse(Transcript, null, null));
        }
    }
}
