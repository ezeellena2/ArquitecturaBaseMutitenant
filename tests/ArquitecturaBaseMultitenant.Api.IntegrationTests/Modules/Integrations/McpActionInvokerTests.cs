using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

public sealed class McpActionInvokerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CredentialId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();
    private static readonly Guid Key = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();

    [Theory]
    [InlineData("users.invite", "POST api/users/invitations", AssistantActionKind.Create, AssistantActionEffect.SendsMessage)]
    [InlineData("users.edit", "PUT api/users/{memberId}", AssistantActionKind.Edit, AssistantActionEffect.None)]
    [InlineData("users.remove", "DELETE api/users/{memberId}", AssistantActionKind.Remove, AssistantActionEffect.SendsMessage)]
    [InlineData("roles.create", "POST api/roles", AssistantActionKind.Create, AssistantActionEffect.None)]
    [InlineData("roles.edit", "PUT api/roles/{id}", AssistantActionKind.Edit, AssistantActionEffect.None)]
    [InlineData("roles.remove", "DELETE api/roles/{id}", AssistantActionKind.Remove, AssistantActionEffect.None)]
    [InlineData("catalogoptions.edit", "PUT api/organization/forms/catalogs/{id}", AssistantActionKind.Edit, AssistantActionEffect.None)]
    public async Task A_failed_action_validation_never_calls_the_service_writer(string id, string route,
        AssistantActionKind kind, AssistantActionEffect effect)
    {
        var definition = Action(id, route, kind, effect);
        var source = new Source(definition) { ValidationError = TestValidationError };
        var writer = new Writer(route);
        var invoker = Create(source, writer, new Store());
        var arguments = ArgumentsOf(definition);

        var result = await invoker.InvokeAsync(source, definition, ToolName(definition), arguments, new Caller(), Ct);

        Assert.Equal(TestValidationError, result.Error);
        Assert.Equal(1, source.ValidationCalls);
        Assert.Equal(0, writer.Writes);
    }

    [Fact]
    public async Task A_role_company_cannot_borrow_the_permission_held_in_another_company()
    {
        var definition = Action("roles.edit", "PUT api/roles/{id}", AssistantActionKind.Edit, AssistantActionEffect.None);
        var source = new Source(definition) { Company = CompanyId };
        var writer = new Writer(definition.SaveRoute);
        var invoker = Create(source, writer, new Store());
        var caller = new Caller() { AllowedCompany = Guid.NewGuid() };

        var result = await invoker.InvokeAsync(source, definition, ToolName(definition), ArgumentsOf(definition), caller, Ct);

        Assert.Equal(CompanyErrors.NotFound, result.Error);
        Assert.Equal(0, writer.Writes);
    }

    [Fact]
    public async Task Replaying_a_success_uses_only_the_technical_reference_and_does_not_call_the_writer_twice()
    {
        var definition = Action("roles.create", "POST api/roles", AssistantActionKind.Create, AssistantActionEffect.None);
        var source = new Source(definition);
        var writer = new Writer(definition.SaveRoute);
        var store = new Store();
        var invoker = Create(source, writer, store);
        var arguments = ArgumentsOf(definition);

        var first = await invoker.InvokeAsync(source, definition, ToolName(definition), arguments, new Caller(), Ct);
        var replay = await invoker.InvokeAsync(source, definition, ToolName(definition), arguments, new Caller(), Ct);

        Assert.True(first.IsSuccess);
        Assert.True(replay.IsSuccess);
        Assert.Equal(JsonSerializer.Serialize(first.Value), JsonSerializer.Serialize(replay.Value));
        Assert.Equal(((Guid?)TenantId, CredentialId, Key, "mcp:roles_create_v1"), store.Scope);
        Assert.Equal(1, writer.Writes);
        Assert.Equal(1, source.ValidationCalls);
    }

    [Fact]
    public async Task A_write_cut_by_the_statement_timeout_releases_the_key_so_the_retry_creates_once()
    {
        var definition = Action("roles.create", "POST api/roles", AssistantActionKind.Create, AssistantActionEffect.None);
        var source = new Source(definition);
        var writer = new Writer(definition.SaveRoute) { FailNext = new StatementTimeout() };
        var store = new Store();
        var invoker = Create(source, writer, store);
        var arguments = ArgumentsOf(definition);

        await Assert.ThrowsAsync<StatementTimeout>(() =>
            invoker.InvokeAsync(source, definition, ToolName(definition), arguments, new Caller(), Ct));
        var retry = await invoker.InvokeAsync(source, definition, ToolName(definition), arguments, new Caller(), Ct);

        Assert.True(retry.IsSuccess, retry.IsFailure ? retry.Error.Code : null);
        Assert.Equal(1, writer.Commits);
        Assert.Equal(1, store.Releases);
    }

    [Fact]
    public async Task A_stale_version_leaves_the_writer_uninvoked()
    {
        var definition = Action("roles.edit", "PUT api/roles/{id}", AssistantActionKind.Edit, AssistantActionEffect.None);
        var source = new Source(definition);
        var writer = new Writer(definition.SaveRoute);
        var invoker = Create(source, writer, new Store());

        var result = await invoker.InvokeAsync(source, definition, ToolName(definition),
            JsonSerializer.SerializeToElement(new { target = TargetId, version = 17 }), new Caller(), Ct);

        Assert.Equal("General.ConcurrencyConflict", result.Error.Code);
        Assert.Equal(0, writer.Writes);
    }

    [Theory]
    [InlineData("assistants.remove")]
    [InlineData("missingforms.dismiss")]
    [InlineData("unansweredtopics.dismiss")]
    public async Task Other_actions_with_a_target_accept_but_do_not_require_a_version(string id)
    {
        var action = Action(id, "POST api/items/{id}/dismiss", AssistantActionKind.Other, AssistantActionEffect.None);
        var source = new Source(action);
        var writer = new Writer(action.SaveRoute);
        var invoker = Create(source, writer, new Store());
        var schema = McpActionSchema.Of(action, ((IAssistantActionSource)source).Texts);
        Assert.True(schema.GetProperty("properties").TryGetProperty("version", out _));
        Assert.DoesNotContain(schema.GetProperty("required").EnumerateArray(), value => value.GetString() == "version");

        var stale = await invoker.InvokeAsync(source, action, ToolName(action),
            JsonSerializer.SerializeToElement(new { target = TargetId, version = 17 }), new Caller(), Ct);
        Assert.Equal("General.ConcurrencyConflict", stale.Error.Code);
        Assert.Equal(0, writer.Writes);
        var invalid = await invoker.InvokeAsync(source, action, ToolName(action),
            JsonSerializer.SerializeToElement(new { target = TargetId, version = -1 }), new Caller(), Ct);
        Assert.True(invalid.IsFailure);
        Assert.Equal(0, writer.Writes);
        var current = await invoker.InvokeAsync(source, action, ToolName(action), ArgumentsOf(action), new Caller(), Ct);
        Assert.True(current.IsSuccess, current.Error.Code);
        var previous = await invoker.InvokeAsync(source, action, ToolName(action),
            JsonSerializer.SerializeToElement(new { target = TargetId }), new Caller(), Ct);
        Assert.True(previous.IsSuccess, previous.Error.Code);
        Assert.Equal(2, writer.Writes);
    }

    [Fact]
    public async Task Revocation_while_rebuilding_a_receipt_blocks_the_replay_without_writing_again()
    {
        var action = Action("roles.create", "POST api/roles", AssistantActionKind.Create, AssistantActionEffect.None);
        var source = new Source(action);
        var writer = new Writer(action.SaveRoute);
        var caller = new Caller();
        var store = new Store { DuringReplay = () => caller.Allowed = false };
        var invoker = Create(source, writer, store);

        Assert.True((await invoker.InvokeAsync(source, action, ToolName(action), ArgumentsOf(action), caller, Ct)).IsSuccess);
        var replay = await invoker.InvokeAsync(source, action, ToolName(action), ArgumentsOf(action), caller, Ct);

        Assert.Equal(CapabilityErrors.NotAvailable, replay.Error);
        Assert.Equal(1, writer.Commits);
        Assert.Equal(0, store.Releases);
    }

    private static readonly Error TestValidationError = new ValidationError(new Dictionary<string, string[]>
    {
        ["name"] = [ValidationError.ErrorCode],
    });

    [Theory]
    [InlineData("success")]
    [InlineData("error")]
    [InlineData("exception")]
    [InlineData("cancel")]
    public async Task Only_the_authorized_versioned_write_has_a_channel_without_a_key(string outcome)
    {
        var action = Action("roles.edit", "PUT api/roles/{id}", AssistantActionKind.Edit, AssistantActionEffect.None);
        var source = new Source(action);
        var actor = new CurrentIntegration();
        var binding = new IdempotentRequestContext();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var checks = 0;
        var caller = new Caller
        {
            DuringCheck = () =>
            {
                Assert.Null(AuditActorResolver.ForWrite(actor, TenantId, binding).Channel);
                checks++;
            },
        };
        var writer = new Writer(action.SaveRoute)
        {
            DuringWrite = async ct =>
            {
                Assert.Equal(2, checks);
                await Task.Yield();
                Assert.Null(binding.Request);
                Assert.Null(binding.ActionCaller);
                Assert.Null(binding.ActionOwner);
                var audited = AuditActorResolver.ForWrite(actor, TenantId, binding);
                Assert.Equal(CredentialId, audited.Id);
                Assert.Equal(Domain.Auditing.AuditChannel.Mcp, audited.Channel);
                if (outcome == "exception") throw new StatementTimeout();
                if (outcome == "error") return TestValidationError;
                if (outcome == "cancel") await stop.CancelAsync();
                ct.ThrowIfCancellationRequested();
                return new McpActionWriteResult(new { version = 20 });
            },
        };
        var store = new Store();
        var invoker = new McpActionInvoker([writer], Invoker(source, store, actor, binding), actor, new CurrentTenant());
        Task<Result<object>> SaveAsync() => invoker.InvokeAsync(source, action, ToolName(action), ArgumentsOf(action), caller, stop.Token);

        if (outcome == "exception") await Assert.ThrowsAsync<StatementTimeout>(SaveAsync);
        else if (outcome == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(SaveAsync);
        else
        {
            var result = await SaveAsync();
            if (outcome == "error") Assert.Equal(TestValidationError, result.Error);
            else Assert.True(result.IsSuccess, result.Error.Code);
        }

        Assert.Equal(outcome == "success" ? 3 : 2, checks);
        Assert.Equal(1, writer.Writes);
        Assert.Equal(Guid.Empty, store.Scope.Key);
        Assert.Null(binding.CommittedBinding);
        Assert.Null(binding.UnreservedMcpOwner);
        Assert.Null(AuditActorResolver.ForWrite(actor, TenantId, binding).Channel);
    }

    private static McpActionInvoker Create(Source source, Writer writer, Store store)
    {
        var binding = new IdempotentRequestContext();
        writer.Binding = binding;
        var actor = new CurrentIntegration();
        return new McpActionInvoker([writer], Invoker(source, store, actor, binding), actor, new CurrentTenant());
    }

    internal static ActionSaveInvoker Invoker(Source source, Store store, ICurrentUser actor, IdempotentRequestContext binding) =>
        new(new ReadOnly(source), store, actor, new CurrentTenant(), store, binding, Options.Create(new IdempotencyOptions()), TimeProvider.System);

    internal static AssistantActionDefinition Action(string id, string route, AssistantActionKind kind, AssistantActionEffect effect) =>
        new()
        {
            Id = id,
            Version = 1,
            SaveRoute = route,
            Kind = kind,
            Effect = effect,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.roles.detail",
            Confirmation = AssistantActionConfirmation.Page,
            Requirement = AssistantActionRequirement.Organization("roles.manage"),
            Target = kind == AssistantActionKind.Create ? null : new("GET api/roles/{id}"),
        };

    private static JsonElement ArgumentsOf(AssistantActionDefinition action)
    {
        var fields = new Dictionary<string, object>();
        if (action.Target is not null)
        {
            fields["target"] = TargetId;
            fields["version"] = 19;
        }
        if (action.Kind == AssistantActionKind.Create || action.Effect != AssistantActionEffect.None)
            fields["idempotencyKey"] = Key;
        return JsonSerializer.SerializeToElement(fields);
    }

    private static string ToolName(AssistantActionDefinition definition) => definition.Id.Replace('.', '_') + "_v1";

    internal sealed class Caller : ICapabilityCaller
    {
        internal Guid? AllowedCompany { get; init; }
        public Access? Access => Domain.Users.Access.Business;
        internal string? DisabledModule { get; set; }
        internal bool Allowed { get; set; } = true;
        internal Action? DuringCheck { get; init; }
        public CapabilityChannel Channel { get; init; } = CapabilityChannel.Mcp;
        public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<Guid>?>(null);
        public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
            CancellationToken cancellationToken)
        {
            DuringCheck?.Invoke();
            return Task.FromResult(Allowed && (module is null || module != DisabledModule) && (companyId is null || companyId == AllowedCompany));
        }
    }

    internal sealed class ReadOnly(Source source) : ICapabilityReadOnlyScope
    {
        public Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
            CancellationToken cancellationToken) where TService : notnull =>
            work((TService)(object)new IAssistantActionSource[] { source }, cancellationToken);
        public bool IsStatementTimeout(Exception exception) => exception is StatementTimeout;
    }

    private sealed class StatementTimeout : Exception;

    private sealed class CurrentIntegration : ICurrentUser
    {
        public Guid? UserId => null;
        public Access? Access => Domain.Users.Access.Business;
        public Guid? IntegrationCredentialId => CredentialId;
    }

    internal sealed class CurrentTenant : ITenantContext
    {
        public Guid? TenantId => McpActionInvokerTests.TenantId;
        public Guid RequiredTenantId => McpActionInvokerTests.TenantId;
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
    }

    internal sealed class Source(AssistantActionDefinition definition) : IAssistantActionSaveSource
    {
        internal uint Version { get; set; } = 19;
        internal bool NeedsScreen { get; set; }
        internal IReadOnlyList<AssistantActionReference> References { get; set; } = [];
        internal Guid? Company { get; init; }
        internal Error? ValidationError { get; init; }
        internal int ValidationCalls { get; private set; }
        public IReadOnlyList<AssistantActionDefinition> Definitions { get; } = [definition];

        public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct) =>
            Task.FromResult(Result.Success(new AssistantActionResolution(definition, draft.TargetId, Version, []) { CompanyId = Company, NeedsScreen = NeedsScreen }));

        public Task<Result<AssistantActionSaveRequest>> ValidateAsync(AssistantActionResolution resolution, uint? expectedVersion, CancellationToken ct)
        {
            ValidationCalls++;
            return Task.FromResult(ValidationError is { } error
                ? Result.Failure<AssistantActionSaveRequest>(error)
                : Result.Success(new AssistantActionSaveRequest(new object(), Company)));
        }

        public Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct) =>
            Task.FromResult(Result.Success(new AssistantActionReview(new(resolution.TargetId!.Value, "Rol", Version), [])
            { NeedsScreen = NeedsScreen, References = References }));
        public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Writer(string route) : IMcpActionWriter
    {
        public IReadOnlyList<string> SaveRoutes { get; } = [route];
        internal int Writes { get; private set; }
        internal IdempotentRequestContext? Binding { get; set; }
        internal Func<CancellationToken, Task<Result<McpActionWriteResult>>>? DuringWrite { get; init; }
        internal Exception? FailNext { get; set; }
        internal int Commits { get; private set; }
        public Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
        {
            Writes++;
            if (DuringWrite is not null) return DuringWrite(ct);
            if (FailNext is { } failure)
            {
                FailNext = null;
                throw failure;
            }
            Commits++;
            if (Binding?.Request is null)
                return Task.FromResult<Result<McpActionWriteResult>>(new McpActionWriteResult(new { version = 20 }));
            var receipt = IntegrationWriteReceipts.RoleCreated(TargetId);
            Binding.CommitBinding(receipt.Reference.Kind, receipt.Reference.Id);
            return Task.FromResult<Result<McpActionWriteResult>>(McpActionWriteResult.FromReceipt(receipt));
        }
    }

    internal sealed class Store : IIdempotencyStore, IDurableIdempotencyService
    {
        private IdempotentReference? _reference;
        private bool _reserved;
        /// <summary>La reserva quedó de una copia que se cortó y ya pasó el tope.</summary>
        internal bool Stale { get; init; }
        internal (Guid? Tenant, Guid Actor, Guid Key, string Route) Scope { get; private set; }
        internal int Releases { get; private set; }
        internal Action? DuringReplay { get; init; }
        internal bool SkipDurable { get; set; }

        public Task<IdempotencyReservation> ReserveAsync(Guid? tenantId, Guid userId, Guid key, string bodyHash, string route,
            CancellationToken ct)
        {
            Scope = (tenantId, userId, key, route);
            if (_reference is { } reference)
                return Task.FromResult(new IdempotencyReservation(Key, IdempotencyReservationState.Replay, reference.StatusCode, Reference: reference));
            if (_reserved) return Task.FromResult(new IdempotencyReservation(Key, IdempotencyReservationState.InProgress));
            _reserved = true;
            return Task.FromResult(new IdempotencyReservation(Key, IdempotencyReservationState.Reserved));
        }

        public Task CompleteReferenceAsync(Guid id, IdempotentReference reference, CancellationToken cancellationToken)
        {
            _reference = reference;
            _reserved = false;
            return Task.CompletedTask;
        }

        public Task CompleteAsync(Guid id, int statusCode, string responseBody, string? responseLocation, CancellationToken ct) =>
            throw new InvalidOperationException("The global store cannot hold tool output.");
        public Task<Guid?> TakeOverStaleAsync(Guid id, DateTime createdBeforeUtc, CancellationToken cancellationToken)
        {
            Assert.InRange(TimeProvider.System.GetUtcNow().UtcDateTime - createdBeforeUtc, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(16));
            return Task.FromResult<Guid?>(Stale ? Guid.NewGuid() : null);
        }

        public Task ReleaseAsync(Guid id, CancellationToken ct)
        {
            Releases++;
            _reserved = false;
            return Task.CompletedTask;
        }
        public Task<int> CleanupExpiredAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<Result<IdempotentReference?>> ValidateAsync(IdempotentRequest request, CancellationToken ct) =>
            Task.FromResult(Result.Success<IdempotentReference?>(SkipDurable ? null : _reference));

        public Task<Result<IdempotentReplayResponse>> ReplayAsync(string kind, Guid targetId, CancellationToken ct)
        {
            DuringReplay?.Invoke();
            return Task.FromResult(Result.Success(IntegrationWriteReceipts.RoleCreated(targetId)));
        }

        public Task<Result<IReadOnlyList<Guid>>> ListTenantsWithExpiredAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<Result<int>> PurgeExpiredBatchAsync(int batchSize, CancellationToken ct) => throw new NotSupportedException();
    }
}
