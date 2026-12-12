using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentService(IAssistantAgentRepository repository, ModuleLimitResolver limits,
    ITenantContext tenant, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantAgentService> logger,
    IRequestValidator validator, ICapabilityReadOnlyScope readOnly,
    IAssistantAgentSimulation? simulation = null, AssistantChannelAvailabilityGuard? availability = null) : IAssistantAgentService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<Result<ConversationAgentConfig>> GetAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentConfig>(logger, clock, "AssistantAgentGet", () => ReadAsync(false, cancellationToken));

    public Task<Result<ConversationAgentConfig>> GetRuntimeAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentConfig>(logger, clock, "AssistantAgentGetRuntime", () => ReadAsync(true, cancellationToken));

    public Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantAgentCheckChat", async () =>
        {
            if (availability is null || tenant.TenantKind != TenantKind.Business || tenant.TenantId is null || !Enum.IsDefined(inbox))
                return AssistantErrors.ChannelUnavailable;
            var config = await ReadAsync(true, ct);
            return config.IsFailure ? config.Error : await availability.CheckAsync(config.Value, inbox, ct);
        });

    public Task<ConversationQuotaResponse?> ReadQuotaAsync(CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "AssistantAgentReadQuota", () => ReadQuotaCoreAsync(ct));

    public Task<Result<PagedResult<StructuredOfferFormOption>>> ListOfferFormOptionsAsync(
        ConversationAgentFormOptionsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<StructuredOfferFormOption>>(logger, clock, "AssistantAgentListForms", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (tenant.TenantKind != TenantKind.Business || tenant.TenantId is null) return AssistantErrors.ChannelUnavailable;
            return await readOnly.RunAsync<IStructuredFormSource, PagedResult<StructuredOfferFormOption>>(
                (source, token) => source.ListOfferFormOptionsAsync(request, token), ct);
        });

    public Task<Result<ConversationAgentVersions>> SaveAsync(ConversationAgentConfig request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentVersions>(logger, clock, "AssistantAgentSave", async () =>
        {
            var maximums = (await ReadLimitCeilingsAsync(cancellationToken)).Maximums;
            if (AssistantAgentPolicy.Validate(request, maximums) is { } error) return error;
            var draft = Seal(request);
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => SaveLockedAsync(request, draft, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : new ConversationAgentVersions(saved.Value.Agent.Version, saved.Value.Knowledge?.Version ?? 0);
        });

    public Task<Result<ConversationAgentTestResult>> TestAsync(ConversationAgentTest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentTestResult>(logger, clock, "AssistantAgentTest", async () =>
        {
            if (request.Messages is not { Count: >= 1 and <= 5 }
                || request.Messages.Any(message => string.IsNullOrWhiteSpace(message) || message.Length > TextLimits.AssistantMessage))
                return FieldErrors.On(AssistantAgentErrors.Invalid, "messages");
            if (!Enum.IsDefined(request.Inbox)) return FieldErrors.On(AssistantAgentErrors.Invalid, "inbox");
            if (simulation is null) return AssistantErrors.ChannelUnavailable;
            var config = await ReadAsync(true, cancellationToken);
            return config.IsFailure ? config.Error : await simulation.SimulateAsync(config.Value, request, cancellationToken);
        });

    private async Task<Result<ConversationAgentConfig>> ReadAsync(bool runtime, CancellationToken ct)
    {
        var agent = await repository.FindPrimaryAsync(false, ct);
        var knowledge = await repository.FindKnowledgeAsync(false, ct);
        var ceilings = await ReadLimitCeilingsAsync(ct);
        var choices = agent is null ? null : JsonSerializer.Deserialize<ConversationAgentLimits>(agent.Limits, Json);
        var selected = new ConversationAgentLimits(ceilings.For(choices?.Customers, runtime), ceilings.For(choices?.Internal, runtime));
        var cases = ConversationCasePolicy.KeepFallback(ReadCases(agent));
        cases[^1] = cases[^1] with { Name = AssistantTexts.Get("Assistant.Agent.Fallback") };
        return new ConversationAgentConfig(
            agent?.Profile is { } profile ? JsonSerializer.Deserialize<ConversationAgentProfile>(profile, Json) : null,
            cases,
            selected, agent?.Version ?? 0,
            knowledge is null ? null : JsonSerializer.Deserialize<ConversationAgentKnowledge>(knowledge.Sections, Json), knowledge?.Version)
        {
            Maximums = new(ceilings.Maximums.MaxReplyLength, ceilings.Maximums.RepliesPerDay, ceilings.Maximums.FormOffersPerDay),
            ConversationQuota = runtime ? null : await ReadQuotaCoreAsync(ct),
        };
    }

    private Task<ConversationQuotaResponse?> ReadQuotaCoreAsync(CancellationToken ct) =>
        availability?.ReadQuotaAsync(ct) ?? Task.FromResult<ConversationQuotaResponse?>(null);

    private async Task<Result<SavedAgent>> SaveLockedAsync(ConversationAgentConfig request, SealedAgent draft, CancellationToken ct)
    {
        await repository.LockAsync(ct);
        var agent = await repository.FindPrimaryAsync(true, ct);
        if ((agent?.Version ?? 0) != request.Version) return RequestErrors.ConcurrencyConflict;
        var knowledge = await repository.FindKnowledgeAsync(true, ct);
        if (draft.Knowledge is not null && (knowledge?.Version ?? 0) != (request.KnowledgeVersion ?? 0))
            return RequestErrors.ConcurrencyConflict;

        var previousFallback = ReadCases(agent).FirstOrDefault(item => item.IsFallback == true);
        var cases = ConversationCasePolicy.KeepFallback(request.Cases, previousFallback);
        if (agent is null) repository.Add(agent = AssistantAgent.CreatePrimary());
        agent.Update(request.Profile?.Name.Trim() ?? string.Empty, draft.Profile, JsonSerializer.Serialize(cases, Json), draft.Limits);
        if (draft.Knowledge is not null)
        {
            if (knowledge is null) repository.Add(knowledge = AssistantKnowledge.Create(draft.Knowledge));
            else knowledge.Update(draft.Knowledge);
        }
        return new SavedAgent(agent, knowledge);
    }

    private async Task<LimitCeilings> ReadLimitCeilingsAsync(CancellationToken ct) =>
        new(await limits.ResolveAsync(AssistantModuleLimitContributor.ReplyLengthKey, tenant.TenantId, ct),
            await limits.ResolveAsync(AssistantModuleLimitContributor.RepliesPerDayKey, tenant.TenantId, ct),
            await limits.ResolveAsync(AssistantModuleLimitContributor.FormOffersPerDayKey, tenant.TenantId, ct));

    private static ConversationAgentCase[] ReadCases(AssistantAgent? agent) =>
        agent is null ? [] : JsonSerializer.Deserialize<ConversationAgentCase[]>(agent.Cases, Json) ?? [];

    private static SealedAgent Seal(ConversationAgentConfig request) =>
        new(request.Profile is null ? null : JsonSerializer.Serialize(request.Profile, Json),
            JsonSerializer.Serialize(request.Limits, Json),
            request.Knowledge is null ? null : JsonSerializer.Serialize(request.Knowledge, Json));

    private sealed record SealedAgent(string? Profile, string Limits, string? Knowledge)
    {
        public override string ToString() => nameof(SealedAgent);
    }

    private sealed record SavedAgent(AssistantAgent Agent, AssistantKnowledge? Knowledge);

    private sealed record LimitCeilings(ModuleLimitCeiling Length, ModuleLimitCeiling Replies, ModuleLimitCeiling Offers)
    {
        internal ConversationAgentInboxLimits Maximums => new(Length.Count!.Value, Replies.Count!.Value, Offers.Count!.Value, null);

        internal ConversationAgentInboxLimits For(ConversationAgentInboxLimits? value, bool runtime) =>
            (value ?? new ConversationAgentInboxLimits(0, 0, 0, null)) with
            {
                MaxReplyLength = Select(Length, value?.MaxReplyLength, runtime),
                RepliesPerDay = Select(Replies, value?.RepliesPerDay, runtime),
                FormOffersPerDay = Select(Offers, value?.FormOffersPerDay, runtime),
            };

        private static int Select(ModuleLimitCeiling ceiling, int? value, bool runtime)
        {
            var stored = value is > 0 ? value : null;
            return runtime || stored is null ? ceiling.Effective(stored) : stored.Value;
        }
    }
}
