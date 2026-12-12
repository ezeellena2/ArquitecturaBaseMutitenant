using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormMissingTopicSink(ConversationTopicWriter<FormMissingTopic> writer,
    IConversationTopicRepository<FormMissingTopic> topics, IFeatureService features, TimeProvider clock, ILogger<FormMissingTopicSink> logger)
    : IStructuredMissingFormSink
{
    public Task RecordAsync(StructuredMissingForm report, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FormMissingTopicRecord", async () =>
        {
            if (await features.IsEnabledAsync("forms", ct))
                await writer.RecordAsync(report, (name, description, at) => new FormMissingTopic(name, description, at), ct);
            return Result.Success();
        });

    public Task<IReadOnlyList<string>> ListReviewedAsync(int limit, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "FormMissingTopicListReviewed", async () =>
            await features.IsEnabledAsync("forms", ct) ? await topics.ListReviewedAsync(limit, ct) : []);
}
