using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpActionInvokerTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>El consumidor usa la identidad autenticada y un comprobante de prueba. No activa el canal.</summary>
public sealed class ActionSaveInvokerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Recovering_the_receipt_preserves_the_original_audit_entry()
    {
        var f = new Fixture();
        var tenant = new CurrentTenant();
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=audit_model_test").Options, tenant);
        f.DuringWrite = binding =>
        {
            new AuditLog(db, tenant, f, TimeProvider.System, binding)
                .Record(AuditAction.Custom, "Role", f.Request.Key, new Dictionary<string, object?>());
            return Task.CompletedTask;
        };

        Assert.True((await f.InvokeAsync()).IsSuccess);
        var original = Assert.Single(db.ChangeTracker.Entries<AuditEntry>()).Entity;
        Assert.Equal(AuditActorKind.User, original.ActorKind);
        Assert.Equal(f.UserId, original.ActorId);
        f.Source.Version++;
        Assert.True((await f.InvokeAsync()).IsSuccess);
        Assert.Same(original, Assert.Single(db.ChangeTracker.Entries<AuditEntry>()).Entity);
        Assert.Equal(1, f.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_edit_replays_before_version_check_on_another_copy(bool onlyReservation)
    {
        var f = new Fixture();
        var first = await f.InvokeAsync();
        Assert.True(first.IsSuccess, first.Error.Code);
        Assert.Equal(f.UserId, f.Store.Scope.Actor);
        Assert.Equal(f.Request.Key, f.Store.Scope.Key);
        f.Source.Version++;
        f.Store.SkipDurable = onlyReservation;
        var second = await f.InvokeAsync();
        Assert.True(second.IsSuccess, second.Error.Code);
        Assert.Equal(first.Value, second.Value);
        Assert.Equal(1, f.Writes);
        Assert.Equal(1, f.Source.ValidationCalls);
        Assert.Equal(0, f.Store.Releases);
    }

    [Fact]
    public async Task The_second_copy_cannot_write_while_the_first_owns_the_key()
    {
        var f = new Fixture();
        f.DuringWrite = async _ => Assert.Equal(RequestErrors.InProgress, (await f.InvokeAsync()).Error);

        Assert.True((await f.InvokeAsync()).IsSuccess);
        Assert.Equal(1, f.Writes);
        Assert.Equal(0, f.Store.Releases);
    }

    [Fact]
    public async Task A_stale_edit_releases_its_unused_reservation_and_never_writes()
    {
        var f = new Fixture();
        f.Source.Version++;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.InvokeAsync()).Error);
        Assert.Equal(1, f.Store.Releases);
        Assert.Equal(0, f.Writes);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("module")]
    public async Task Losing_access_after_commit_hides_the_response_but_keeps_the_receipt(string change)
    {
        var f = new Fixture();
        f.DuringWrite = _ =>
        {
            if (change == "permission") f.Caller.Allowed = false;
            else f.Caller.DisabledModule = "extra";
            return Task.CompletedTask;
        };

        Assert.Equal(CapabilityErrors.NotAvailable, (await f.InvokeAsync()).Error);
        Assert.Equal(CapabilityErrors.NotAvailable, (await f.InvokeAsync()).Error);
        f.Caller.Allowed = true;
        f.Caller.DisabledModule = null;
        Assert.True((await f.InvokeAsync()).IsSuccess);
        Assert.Equal(1, f.Writes);
        Assert.Equal(0, f.Store.Releases);
    }

    [Fact]
    public async Task A_confirmed_proposal_that_loses_access_after_saving_is_told_apart_from_a_rejection()
    {
        var f = new Fixture { Confirmed = true };
        f.DuringWrite = _ =>
        {
            f.Caller.Allowed = false;
            return Task.CompletedTask;
        };
        var saved = await f.ConfirmAsync();
        Assert.True(saved.IsSuccess);
        Assert.Equal(CapabilityErrors.NotAvailable, saved.Value.Withheld);
        // Quien ya no tenía permiso al pedir no se entera de si se guardó.
        Assert.Equal(CapabilityErrors.NotAvailable, (await f.ConfirmAsync()).Error);
        Assert.Equal(1, f.Writes);
    }

    [Theory]
    [InlineData("screen")]
    [InlineData("version")]
    [InlineData("key")]
    [InlineData("identity")]
    [InlineData("module")]
    public async Task A_button_cannot_bypass_the_screen_identity_or_edit_requirements(string missing)
    {
        var f = new Fixture();
        if (missing == "screen") f.Source.NeedsScreen = true;
        if (missing == "identity") f.UserId = null;
        if (missing == "module") f.Caller.DisabledModule = "extra";
        Assert.Equal(CapabilityErrors.NotAvailable, (await f.InvokeAsync(missing)).Error);
        Assert.Equal(0, f.Writes);
    }

    [Fact]
    public async Task A_confirmed_proposal_saves_by_its_identifiers_and_recovers_before_the_version()
    {
        var f = new Fixture { Confirmed = true };
        Assert.Null((await f.RecoverAsync()).Value);
        var first = await f.ConfirmAsync();
        Assert.True(first.IsSuccess, first.Error.Code);
        Assert.False(first.Value.AlreadySaved);
        f.Source.Version++;
        Assert.True((await f.RecoverAsync()).Value?.AlreadySaved);
        var second = await f.ConfirmAsync();
        Assert.True(second.Value.AlreadySaved);
        Assert.Equal(first.Value.Value, second.Value.Value);
        Assert.Equal(1, f.Writes);
        f.Caller.Allowed = false;
        Assert.Equal(CapabilityErrors.NotAvailable, (await f.RecoverAsync()).Error);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("reference")]
    [InlineData("sealedScreen")]
    [InlineData("screen")]
    public async Task A_confirmed_proposal_that_changed_or_needs_the_screen_is_not_saved(string change)
    {
        var f = new Fixture { Confirmed = true, SealedScreen = change == "sealedScreen" };
        if (change == "version") f.Source.Version++;
        if (change == "reference") f.Source.References = [new("role", Guid.CreateVersion7(), 4)];
        if (change == "screen") f.Source.NeedsScreen = true;
        Assert.Equal(change is "version" or "reference" ? RequestErrors.ConcurrencyConflict : CapabilityErrors.NotAvailable,
            (await f.ConfirmAsync()).Error);
        Assert.Equal(0, f.Writes);
        Assert.Equal(1, f.Store.Releases);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reservation_left_by_a_dead_copy_is_taken_over_only_when_it_is_stale(bool stale)
    {
        var f = new Fixture { Store = new Store { Stale = stale } };
        await f.Store.ReserveAsync(null, f.UserId!.Value, f.Request.Key, f.Request.BodyHash, f.Request.Route, Ct);
        var result = await f.InvokeAsync();
        if (stale) Assert.True(result.IsSuccess, result.Error.Code);
        else Assert.Equal(RequestErrors.InProgress, result.Error);
        Assert.Equal(stale ? 1 : 0, f.Writes);
    }

    public static TheoryData<string> Undone() => ["unique", "foreign key", "version", "deadlock", "serialization", "deferred constraint", "canceled"];

    [Theory]
    [MemberData(nameof(Undone))]
    public async Task A_write_the_database_undid_releases_its_key_once_and_the_retry_saves(string failure)
    {
        var f = new Fixture();
        f.DuringWrite = _ =>
        {
            f.DuringWrite = null;
            throw Failure(failure);
        };
        if (failure == "version") Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.InvokeAsync()).Error);
        else await Assert.ThrowsAnyAsync<Exception>(() => f.InvokeAsync());
        Assert.Equal(1, f.Store.Releases);

        var retry = await f.InvokeAsync();
        Assert.True(retry.IsSuccess, retry.Error.Code);
        Assert.Equal(1, f.Store.Releases);
        Assert.Equal(2, f.Writes);
    }

    [Theory]
    [InlineData("connection lost")]
    [InlineData("server shutdown")]
    [InlineData("connection failure")]
    [InlineData("canceled while confirming")]
    public async Task A_commit_without_an_answer_keeps_the_key_because_it_may_have_saved(string failure)
    {
        var f = new Fixture { DuringWrite = _ => throw Failure(failure) };
        await Assert.ThrowsAnyAsync<Exception>(() => f.InvokeAsync());
        Assert.Equal(0, f.Store.Releases);
        Assert.Equal(RequestErrors.InProgress, (await f.InvokeAsync()).Error);
        Assert.Equal(1, f.Writes);
    }

    private static Exception Failure(string name) => name switch
    {
        "unique" => new UniqueConstraintViolationException("unique"),
        "foreign key" => new ForeignKeyViolationException("foreign key"),
        "version" => new ConcurrencyConflictException("version"),
        // Como las envuelve EF, y como llega la restricción diferida que se revisa recién en el commit.
        "deadlock" => new DbUpdateException("save", Postgres(PostgresErrorCodes.DeadlockDetected)),
        "serialization" => new InvalidOperationException("transient", Postgres(PostgresErrorCodes.SerializationFailure)),
        "deferred constraint" => Postgres(PostgresErrorCodes.ForeignKeyViolation),
        "canceled" => new OperationCanceledException(),
        "connection lost" => new NpgsqlException("lost", new IOException("reset")),
        "server shutdown" => Postgres(PostgresErrorCodes.AdminShutdown),
        "connection failure" => Postgres(PostgresErrorCodes.ConnectionFailure),
        "canceled while confirming" => new CommitCanceledException("canceled"),
        _ => throw new InvalidOperationException(name),
    };

    private static PostgresException Postgres(string state) => new("failure", "ERROR", "ERROR", state);

    private sealed class Fixture : ICurrentUser
    {
        private readonly AssistantActionDefinition action = Action("roles.edit", "PUT api/roles/{id}",
            AssistantActionKind.Edit, AssistantActionEffect.None) with
        {
            ConfirmIn = AssistantActionConfirmIn.Chat,
            AlsoRequires = ["extra"],
        };
        private readonly Guid target = Guid.CreateVersion7();
        internal Source Source { get; }
        internal Store Store { get; init; } = new();
        internal bool Confirmed { get; init; }
        internal bool SealedScreen { get; init; }
        internal Caller Caller { get; } = new() { Channel = CapabilityChannel.WhatsApp };
        internal IdempotentRequest Request { get; } = new(Guid.CreateVersion7(), "test-body", "test:roles.edit");
        internal int Writes { get; private set; }
        internal Func<IdempotentRequestContext, Task>? DuringWrite { get; set; }
        public Guid? UserId { get; set; } = Guid.CreateVersion7();
        public Access? Access => Domain.Users.Access.Business;

        internal Fixture() => Source = new Source(action);

        internal async Task<Result<object>> InvokeAsync(string? missing = null)
        {
            var binding = new IdempotentRequestContext();
            var save = Invoker(Source, Store, this, binding);
            var draft = new AssistantActionDraft(action, null, []) { TargetId = target };
            var result = await save.InvokeAsync(Source, new ActionSaveInvoker.Destination(new Writer(this, binding)),
                draft, missing == "version" ? null : 19u,
                Caller, missing == "key" ? null : Request, Ct);
            Assert.Null(binding.Request);
            Assert.Null(binding.CommittedBinding);
            return result;
        }

        private AssistantActionResolution Shown => new(action, target, 19, []) { NeedsScreen = SealedScreen };

        internal Task<Result<AssistantActionSaved>> ConfirmAsync()
        {
            Assert.True(Confirmed);
            var binding = new IdempotentRequestContext();
            return Invoker(Source, Store, this, binding).InvokeAsync(Source, new ActionSaveInvoker.Destination(new Writer(this, binding)),
                Shown, Caller, Request, Ct);
        }

        internal Task<Result<AssistantActionSaved?>> RecoverAsync() =>
            Invoker(Source, Store, this, new IdempotentRequestContext()).RecoverAsync(Shown, Caller, Request, Ct);

        private sealed class Writer(Fixture owner, IdempotentRequestContext binding) : IAssistantActionWriter
        {
            public IReadOnlyList<string> SaveRoutes => [owner.action.SaveRoute];

            public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
            {
                Assert.Equal(owner.Request, binding.Request);
                owner.Writes++;
                if (owner.DuringWrite is not null) await owner.DuringWrite(binding);
                var receipt = IntegrationWriteReceipts.RoleCreated(owner.target);
                binding.CommitBinding(receipt.Reference.Kind, receipt.Reference.Id);
                return AssistantActionWriteResult.FromReceipt(receipt);
            }
        }
    }
}
