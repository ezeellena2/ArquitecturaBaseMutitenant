using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;
using AssistantUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentService(IAssistantAgentRepository repository, ModuleLimitResolver limits,
    ITenantContext tenant, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantAgentService> logger,
    IRequestValidator validator, ICapabilityReadOnlyScope readOnly, ITenantReader organizations,
    IAssistantAgentSimulation? simulation = null, AssistantChannelAvailabilityGuard? availability = null,
    IConversationAgentFormReader? offerForms = null) : IAssistantAgentService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentConfig>(logger, clock, "AssistantAgentGet", () => ReadAsync(agentId, false, ct));

    public Task<Result<ConversationAgentConfig>> GetRuntimeAsync(Guid? agentId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<ConversationAgentConfig>(logger, clock, "AssistantAgentGetRuntime", () => ReadAsync(agentId, true, ct));

    public Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantAgentCheckChat", async () =>
        {
            if (availability is null || tenant.TenantKind != TenantKind.Business || tenant.TenantId is null || !Enum.IsDefined(inbox))
                return AssistantErrors.ChannelUnavailable;
            var config = await ReadAsync(null, true, ct);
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

    public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<ConversationAgentIdentity>>(logger, clock, "AssistantAgentList", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return (await repository.ListAsync(request, ct)).Map(DisplayIdentity);
        });

    public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentFilterCounts>(logger, clock, "AssistantAgentCount", async () =>
        {
            if (await validator.ValidateAsync(new ConversationAgentListRequest { Search = search }, ct) is { } invalid) return invalid;
            return await repository.CountAsync(search, ct);
        });

    public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync<IReadOnlyList<ConversationAgentIdentity>>(logger, clock, "AssistantAgentReadIdentities", async () =>
            ids.Count == 0 ? [] : [.. (await repository.ReadIdentitiesAsync(ids, ct)).Select(DisplayIdentity)]);

    public Task<bool> HasMultipleActiveAsync(CancellationToken ct) =>
        OperationLog.RunQuietValueAsync<bool>(logger, clock, "AssistantAgentHasMultipleActive", () => repository.HasMultipleActiveAsync(ct));

    public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync<bool>(logger, clock, "AssistantAgentLockActive", () => repository.LockActiveAsync(agentId, ct));

    public Task<Result<ConversationAgentIdentity>> CreateAsync(string? name, CancellationToken ct) => CreateAsync(name, null, ct);

    public Task<Result> EnsurePrimaryAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantAgentEnsurePrimary", async () =>
        {
            // Un principal que ya existe no se toca: escribirlo le cambiaría la versión a quien lo tiene abierto.
            if (await repository.FindAsync(null, false, ct) is not null) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await repository.LockAsync(token);
                await EnsurePrimaryLockedAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<ConversationAgentIdentity>> CreateAsync(string? name, Action<Guid>? bind, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentIdentity>(logger, clock, "AssistantAgentCreate", async () =>
        {
            // El mismo tipo de texto que el nombre del perfil al editar: nombre de organización, con los espacios colapsados.
            if (TextNormalizer.CleanName(name) is not { } label) return FieldErrors.Validation("name", ValidationTexts.Required);
            if (label.Length > TextLimits.OrganizationName) return FieldErrors.Validation("name", ValidationTexts.MaxLength);
            try
            {
                var saved = await unitOfWork.ExecuteInTransactionAsync<Result<AssistantAgent>>(async token =>
                {
                    await repository.LockAsync(token);
                    var primary = await EnsurePrimaryLockedAsync(token);
                    if (PrimaryHoldsUnstoredName(primary, label)) return FieldErrors.On(ConversationAgentErrors.NameDuplicate, "name");
                    var profile = primary.Profile is { } stored ? JsonSerializer.Deserialize<ConversationAgentProfile>(stored, Json) : null;
                    var copy = AssistantAgent.CopyFrom(primary, label,
                        profile is null ? null : JsonSerializer.Serialize(profile with { Name = label }, Json));
                    repository.Add(copy);
                    bind?.Invoke(copy.Id);
                    return copy;
                }, CommitPolicy.OnSuccess, ct);
                return saved.IsFailure ? saved.Error : Identity(saved.Value);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == AssistantUniqueKeys.AgentName)
            { return FieldErrors.On(ConversationAgentErrors.NameDuplicate, "name"); }
        });

    public Task<Result<VersionResponse>> SetActiveAsync(Guid id, bool active, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "AssistantAgentSetActive", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<AssistantAgent>>(async token =>
            {
                await repository.LockAsync(token);
                var agent = await repository.FindAsync(id, true, token);
                if (agent is null) return ConversationAgentErrors.NotFound;
                if (agent.Version != version) return RequestErrors.ConcurrencyConflict;
                if (active) agent.Reactivate();
                else if (agent.Deactivate() is { IsFailure: true } refused) return refused.Error;
                return agent;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    public Task<Result<ConversationAgentVersions>> SaveAsync(Guid? agentId, ConversationAgentConfig request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentVersions>(logger, clock, "AssistantAgentSave", async () =>
        {
            var maximums = (await ReadLimitCeilingsAsync(cancellationToken)).Maximums;
            if (request.Profile is { } profile)
                request = request with { Profile = profile with { Name = TextNormalizer.CleanName(profile.Name) ?? string.Empty } };
            if (AssistantAgentPolicy.Validate(request, maximums) is { } error) return error;
            var draft = Seal(request);
            try
            {
                var saved = await unitOfWork.ExecuteInTransactionAsync(ct => SaveLockedAsync(agentId, request, draft, ct),
                    CommitPolicy.OnSuccess, cancellationToken);
                return saved.IsFailure ? saved.Error : new ConversationAgentVersions(saved.Value.Agent.Version, saved.Value.Knowledge?.Version ?? 0);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == AssistantUniqueKeys.AgentName)
            { return FieldErrors.On(ConversationAgentErrors.NameDuplicate, "profile.name"); }
        });

    public Task<Result<ConversationAgentTestResult>> TestAsync(Guid? agentId, ConversationAgentTest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<ConversationAgentTestResult>(logger, clock, "AssistantAgentTest", async () =>
        {
            if (request.Messages is not { Count: >= 1 and <= 5 }
                || request.Messages.Any(message => string.IsNullOrWhiteSpace(message) || message.Length > TextLimits.AssistantMessage))
                return FieldErrors.On(AssistantAgentErrors.Invalid, "messages");
            if (!Enum.IsDefined(request.Inbox)) return FieldErrors.On(AssistantAgentErrors.Invalid, "inbox");
            var config = await ReadAsync(agentId, true, cancellationToken);
            if (config.IsFailure) return config.Error;
            return simulation is null ? ConversationAgentErrors.Unavailable
                : await simulation.SimulateAsync(config.Value, request, cancellationToken);
        });

    private async Task<Result<ConversationAgentConfig>> ReadAsync(Guid? agentId, bool runtime, CancellationToken ct)
    {
        var agent = await repository.FindAsync(agentId, false, ct);
        if ((agentId is not null && agent is null) || (runtime && agent is { IsActive: false }))
            return ConversationAgentErrors.NotFound;
        var knowledge = await repository.FindKnowledgeAsync(false, ct);
        var ceilings = await ReadLimitCeilingsAsync(ct);
        var config = AssistantAgentDefinitionBuilder.Build(agent, knowledge, ceilings, runtime) with
        {
            Identity = agent is null ? null : Identity(agent),
        };
        return runtime ? config : config with { ConversationQuota = await ReadQuotaCoreAsync(ct) };
    }

    private Task<ConversationQuotaResponse?> ReadQuotaCoreAsync(CancellationToken ct) =>
        availability?.ReadQuotaAsync(ct) ?? Task.FromResult<ConversationQuotaResponse?>(null);

    private async Task<Result<SavedAgent>> SaveLockedAsync(Guid? agentId, ConversationAgentConfig request, SealedAgent draft, CancellationToken ct)
    {
        await repository.LockAsync(ct);
        var agent = await repository.FindAsync(agentId, true, ct);
        if (agentId is not null && agent is null) return ConversationAgentErrors.NotFound;
        if ((agent?.Version ?? 0) != request.Version) return RequestErrors.ConcurrencyConflict;
        var knowledge = await repository.FindKnowledgeAsync(true, ct);
        if (draft.Knowledge is not null && (knowledge?.Version ?? 0) != (request.KnowledgeVersion ?? 0))
            return RequestErrors.ConcurrencyConflict;

        var previousCases = AssistantAgentDefinitionBuilder.ReadCases(agent);
        var previousFallback = previousCases.FirstOrDefault(item => item.IsFallback == true);
        var cases = ConversationCasePolicy.KeepFallback(request.Cases, previousFallback);
        if (!await ConversationAgentFormAudiencePolicy.ChangedTargetsAreOfferedAsync(offerForms, cases, previousCases, ct))
            return FieldErrors.On(AssistantAgentErrors.Invalid, "cases");
        if (agent is null) repository.Add(agent = AssistantAgent.CreatePrimary());
        var name = request.Profile?.Name ?? (agent.Name.Length == 0 ? DefaultName : agent.Name);
        if (!agent.IsPrimary && PrimaryHoldsUnstoredName(await EnsurePrimaryLockedAsync(ct), name))
            return FieldErrors.On(ConversationAgentErrors.NameDuplicate, "profile.name");
        agent.Update(name, draft.Profile, JsonSerializer.Serialize(cases, Json), draft.Limits);
        if (draft.Knowledge is not null)
        {
            if (knowledge is null) repository.Add(knowledge = AssistantKnowledge.Create(draft.Knowledge));
            else knowledge.Update(draft.Knowledge);
        }
        return new SavedAgent(agent, knowledge);
    }

    private async Task<AssistantAgent> EnsurePrimaryLockedAsync(CancellationToken ct)
    {
        var primary = await repository.FindAsync(null, true, ct);
        if (primary is not null) return primary;
        repository.Add(primary = AssistantAgent.CreatePrimary());
        primary.SetName(await PrimaryNameAsync(ct));
        return primary;
    }

    /// <summary>
    /// Un principal de E23 todavía no tiene su clave guardada (la migración de E24 la dejó nula). No se completa al dar de alta
    /// o editar otro asistente, porque escribir su fila le cambiaría la versión a quien lo tiene abierto: la unicidad contra él se
    /// compara acá, bajo el mismo lock del directorio, con el nombre que muestra.
    /// </summary>
    private static bool PrimaryHoldsUnstoredName(AssistantAgent primary, string name) =>
        primary.NormalizedName is null && name.Length > 0 &&
        AssistantAgent.NameKey(primary.Name.Length == 0 ? DefaultName : primary.Name) == AssistantAgent.NameKey(name);

    /// <summary>El principal lleva el nombre de la organización; sin él, el texto por defecto.</summary>
    private async Task<string> PrimaryNameAsync(CancellationToken ct) =>
        await organizations.FindByIdAsync(tenant.RequiredTenantId, ct) is { Name: { Length: > 0 } name } ? name : DefaultName;

    private static string DefaultName => AssistantTexts.Get("Assistant.Agent.DefaultName");

    private static ConversationAgentIdentity Identity(AssistantAgent agent) =>
        DisplayIdentity(new(agent.Id, agent.Name, agent.IsPrimary, agent.IsActive));

    private static ConversationAgentIdentity DisplayIdentity(ConversationAgentIdentity agent) =>
        agent.Name.Length == 0 ? agent with { Name = DefaultName } : agent;

    private async Task<AssistantAgentDefinitionBuilder.LimitCeilings> ReadLimitCeilingsAsync(CancellationToken ct) =>
        new(await limits.ResolveAsync(AssistantModuleLimitContributor.ReplyLengthKey, tenant.TenantId, ct),
            await limits.ResolveAsync(AssistantModuleLimitContributor.RepliesPerDayKey, tenant.TenantId, ct),
            await limits.ResolveAsync(AssistantModuleLimitContributor.FormOffersPerDayKey, tenant.TenantId, ct));

    private static SealedAgent Seal(ConversationAgentConfig request) =>
        new(request.Profile is null ? null : JsonSerializer.Serialize(request.Profile, Json),
            JsonSerializer.Serialize(request.Limits, Json),
            request.Knowledge is null ? null : JsonSerializer.Serialize(request.Knowledge, Json));

    private sealed record SealedAgent(string? Profile, string Limits, string? Knowledge)
    {
        public override string ToString() => nameof(SealedAgent);
    }

    private sealed record SavedAgent(AssistantAgent Agent, AssistantKnowledge? Knowledge);

}
