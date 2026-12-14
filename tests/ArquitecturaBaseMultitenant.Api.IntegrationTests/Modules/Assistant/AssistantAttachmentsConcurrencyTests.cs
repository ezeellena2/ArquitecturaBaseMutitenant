using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-675: el tope de adjuntos pendientes de una conversación se cuenta con el bloqueo de la persona. La subida HTTP toma antes
/// un lugar por persona (429 para la segunda a la vez), así que la carrera se prueba llamando al servicio en alcances paralelos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantAttachmentsConcurrencyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_uploads_with_one_pending_place_left_store_exactly_one_attachment()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await AssistantTestData.PersonalAsync(factory, true);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client);
        var tenant = await AssistantTestData.ActiveTenantAsync(client);
        var conversation = await AssistantTestData.ConversationAsync(factory, tenant, account.UserId, Access.Consumer);
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);
        // Quedan cuatro pendientes y un solo lugar libre.
        for (var index = 0; index < AssistantTechnicalLimits.MaxUnboundAttachmentsPerConversation - 1; index++)
        {
            using var uploaded = await AssistantAttachmentsTests.UploadAsync(client, conversation.Id, conversation.Version,
                Guid.NewGuid(), AssistantAttachmentsTests.Png, "image/png");
            Assert.Equal(System.Net.HttpStatusCode.Created, uploaded.StatusCode);
        }
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            return await UploadAsync(actor, conversation.Id, conversation.Version);
        }, Ct)).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Single(results, result => result.IsSuccess);
        Assert.All(results.Where(result => result.IsFailure),
            result => Assert.Equal(AssistantErrors.AttachmentTooManyPendingCode, result.Error.Code));
    }

    /// <summary>Sube un adjunto con el servicio, en un alcance propio con el actor de la persona y su propia clave de idempotencia.</summary>
    private async Task<Result> UploadAsync(ExecutionActor actor, Guid conversationId, uint version)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var revalidated = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(revalidated.IsSuccess, revalidated.Error.Code);
        using var entered = services.GetRequiredService<IExecutionActorScope>().Enter(revalidated.Value);
        var key = Guid.NewGuid();
        var context = new BoundRequest(new IdempotentRequest(key, key.ToString("N"), $"/api/me/assistant/conversations/{conversationId}/attachments", "https://localhost"));
        var writer = ActivatorUtilities.CreateInstance<AssistantAttachmentWriter>(services, context);
        var service = ActivatorUtilities.CreateInstance<AssistantAttachmentService>(services, writer);
        using var content = new MemoryStream(AssistantAttachmentsTests.Png);
        var uploaded = await service.UploadAsync(conversationId,
            new AssistantUploadRequest("árbol.png", "image/png", AssistantAttachmentsTests.Png.Length, content, version), Ct);
        return uploaded.IsSuccess ? Result.Success() : uploaded.Error;
    }

    private sealed record BoundRequest(IdempotentRequest Request) : IIdempotentRequestContext
    {
        public void CommitBinding(string kind, Guid targetId) { }
    }
}
