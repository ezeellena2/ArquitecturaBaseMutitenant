using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;

internal abstract class ConversationTopicActionSource<TTopic>(IConversationTopicActionReader<TTopic> topics,
    Error notFound) : IAssistantActionPreparationSource
    where TTopic : ConversationTopic
{
    public abstract IReadOnlyList<AssistantActionDefinition> Definitions { get; }
    public abstract ResourceManager Texts { get; }

    protected static AssistantActionDefinition DismissTopic(string id, string module, string permission, string route, AssistantActionScreen screen) => new()
    {
        Id = id,
        Version = 1,
        Kind = AssistantActionKind.Other,
        Requirement = AssistantActionRequirement.Organization(permission),
        Module = module,
        // Los temas los arma el asistente: las dos rutas piden también su módulo.
        AlsoRequires = ["assistant"],
        SaveRoute = $"POST {route}/{{id}}/dismiss",
        Target = new($"GET {route}"),
        Confirmation = AssistantActionConfirmation.RemoveConfirmation,
        Screen = screen,
    };

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken ct) => Task.FromResult(Result.Success<IReadOnlyList<AssistantActionField>>([]));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.Values.Count > 0)
            return new ValidationError(draft.Values.Select(value => value.Field).Distinct(StringComparer.Ordinal)
                .ToDictionary(field => field, _ => new[] { ValidationError.ErrorCode }, StringComparer.Ordinal));
        var topic = draft.TargetId is { } id ? await topics.FindPendingAsync(id, ct)
            : draft.Target is { Length: <= TextLimits.OrganizationName } title && AssistantActionInputs.IsWritten(title)
                ? await topics.FindPendingAsync(ConversationTopic.KeyFor(title), ct) : null;
        return topic is null ? AssistantActionInputs.Invalid("target", notFound.Code)
            : new AssistantActionResolution(draft.Action, topic.Id, topic.Version, []);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct) =>
        resolution.TargetId is { } id && await topics.FindPendingAsync(id, ct) is { } current
            ? new AssistantActionReview(current, []) : notFound;

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken ct)
    {
        if (resolution.TargetId is not { } id || await topics.FindPendingAsync(id, ct) is not { } target)
            return writing ? notFound : AssistantActionInputs.Invalid("target", notFound.Code);
        var version = expectedVersion ?? resolution.BaseVersion;
        if (version != target.Version) return RequestErrors.ConcurrencyConflict;
        return new AssistantActionSaveRequest(new ConversationTopicDismissRequest(id, target.Version));
    }
}
