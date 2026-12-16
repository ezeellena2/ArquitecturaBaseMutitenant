using System.Reflection;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba quién abre transacciones, quién guarda el DbContext y que cada método público de servicio abra a lo sumo
/// una transacción a lo largo de su recorrido. Exige que las escrituras pasen por la unidad de trabajo del caso de uso.
/// </summary>
public sealed partial class TransactionBoundaryTests
{
    private const string UnitOfWorkClass = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.UnitOfWork";
    private const string DbContextClass = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.ApplicationDbContext";
    private const string Registration = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.PersistenceRegistration";
    private const string ReferenceSeed = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed.ReferenceDataSeeder";
    private const string DatabaseSeed = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed.DatabaseSeeder";
    private const string IdempotencyStore = "ArquitecturaBaseMultitenant.Infrastructure.Idempotency.IdempotencyStore";
    private const string FileDispatchDevelopment = "ArquitecturaBaseMultitenant.Infrastructure.Queues.FileDispatchDevelopment";
    // ADR 0068 §5 y 0074: el alcance de solo lectura abre una transacción READ ONLY que siempre se deshace; no guarda ni confirma.
    private const string CapabilityReadOnlyScope = "ArquitecturaBaseMultitenant.Infrastructure.Capabilities.CapabilityReadOnlyScope";
    private const string CacheExtensions = "ArquitecturaBaseMultitenant.Infrastructure.Caching.HybridCacheExtensions";

    private static readonly Assembly[] Production =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void Only_use_case_services_and_the_two_named_seeds_receive_unit_of_work()
    {
        var receivers = Receivers(Production.SelectMany(assembly => assembly.GetTypes())).ToArray();

        // Fuera de los servicios de entrada, solo los dos seeds técnicos. Los helpers trabajan dentro de la
        // transacción que abre el servicio y no reciben IUnitOfWork (ADR 0039).
        Assert.Contains(receivers, type => type.FullName == ReferenceSeed);
        Assert.Contains(receivers, type => type.FullName == DatabaseSeed);
        Assert.Empty(receivers.Where(type => !IsService(type)
            && type.FullName is not (ReferenceSeed or DatabaseSeed))
            .Select(type => type.FullName));

        Assert.Contains(typeof(RogueReceiver), Receivers([typeof(RogueReceiver)]));
        Assert.False(IsService(typeof(RogueReceiver)));
        var moduleHelper = typeof(ArquitecturaBaseMultitenant.Application.Modules.Control.Services.InvalidHelperGuard);
        Assert.True(ApplicationNamespaceShape.IsServices(moduleHelper));
        Assert.Contains(moduleHelper, Receivers([moduleHelper]));
        Assert.False(IsService(moduleHelper));
    }

    [Fact]
    public void Only_use_case_services_and_the_two_named_seeds_call_unit_of_work()
    {
        var callers = Production.SelectMany(CallSites.Calls)
            .Where(call => call.DeclaringType == typeof(IUnitOfWork).FullName
                && call.Method == nameof(IUnitOfWork.ExecuteInTransactionAsync))
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.Contains(ReferenceSeed, callers);
        Assert.Contains(DatabaseSeed, callers);
        Assert.DoesNotContain(callers, owner => owner is not (ReferenceSeed or DatabaseSeed) && !IsService(owner));

        var control = CallSites.Calls(typeof(TransactionBoundaryTests).Assembly);
        Assert.Contains(control, call => call.Owner == typeof(TransactionBoundaryTests).FullName
            && call.DeclaringType == typeof(IUnitOfWork).FullName
            && call.Method == nameof(IUnitOfWork.ExecuteInTransactionAsync));
    }

    [Fact]
    public void Every_public_service_method_opens_at_most_one_transaction()
    {
        var applicationAssembly = Production[0];
        var publicMethods = applicationAssembly.GetTypes()
            .Where(IsService)
            .SelectMany(PublicServiceMethods)
            .ToArray();

        var counts = MethodCallReachability.MaxTargetCallsPerExecution(
            applicationAssembly,
            publicMethods,
            IsUnitOfWorkExecuteInTransaction);

        Assert.Contains(counts.Values, count => count == 1);
        var multiTransactionMethods = counts
            .Where(entry => entry.Value > 1)
            .Select(entry => $"{entry.Key.DeclaringType?.FullName}.{entry.Key.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        // E9: solo la purga horaria de contadores técnicos vencidos (platform.RateLimitCounters, sin organización ni
        // auditoría) drena lotes cortos independientes para no retener locks sobre toda la tabla. Ningún caso de uso
        // abre más de una transacción.
        Assert.Equal(
            ["ArquitecturaBaseMultitenant.Application.Services.Platform.RateLimitService.CleanupExpiredAsync"],
            multiTransactionMethods);
    }

    [Fact]
    public void Detector_rejects_multiple_or_looped_transactions_and_allows_exclusive_branches()
    {
        var probeMethods = PublicServiceMethods(typeof(TransactionProbeService)).ToArray();
        var counts = MethodCallReachability.MaxTargetCallsPerExecution(
            typeof(TransactionBoundaryTests).Assembly,
            probeMethods,
            IsUnitOfWorkExecuteInTransaction)
            .ToDictionary(entry => entry.Key.Name, entry => entry.Value, StringComparer.Ordinal);

        Assert.Equal(0, counts[nameof(TransactionProbeService.ReadOnlyAsync)]);
        Assert.Equal(1, counts[nameof(TransactionProbeService.SingleViaOperationLogAsync)]);
        Assert.Equal(1, counts[nameof(TransactionProbeService.ExclusiveBranchesAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.TwoSequentialAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.IndirectThroughPrivateHelperAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.InsideLoopAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.FallbackInCatchAfterTransactionAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.RecursiveAsync)]);
        Assert.Equal(1, counts[nameof(TransactionProbeService.RecursionBeforeSingleTransactionAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.MutualAAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.MutualBAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.ListForEachAsync)]);
        Assert.Equal(2, counts[nameof(TransactionProbeService.StreamedWritesAsync)]);
    }

    [Fact]
    public void Only_registration_and_implementation_name_concrete_unit_of_work()
    {
        var owners = Production.SelectMany(CallSites.TypeUses)
            .Where(use => use.Type == UnitOfWorkClass)
            .Select(use => use.Owner)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.Contains(Registration, owners);
        Assert.Contains(UnitOfWorkClass, owners);
        Assert.Empty(ConcreteUseViolations(owners));
        Assert.Equal(["Rogue"], ConcreteUseViolations(["Rogue"]));
    }

    [Fact]
    public void Only_unit_of_work_saves_the_ef_context()
    {
        string[] saveMethods = [nameof(DbContext.SaveChanges), nameof(DbContext.SaveChangesAsync)];
        var calls = Production.SelectMany(assembly => CallSites.CallsThatCanReach(assembly, typeof(DbContext), saveMethods)).ToArray();
        var owners = calls.Where(call => !FixesItsDatabase(call))
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.Contains(UnitOfWorkClass, owners);
        Assert.DoesNotContain(owners, owner => owner != UnitOfWorkClass);
        // El guardado de la base solo fija su base para los conversores (ADR 0065) y delega en el de EF: no guarda por su cuenta.
        Assert.Equal(["SaveChanges", "SaveChangesAsync"], calls.Where(FixesItsDatabase).Select(call => call.Method).Order(StringComparer.Ordinal));

        // Detecta también un SaveChangesAsync llamado sobre un contexto con otro nombre.
        Assert.Contains(CallSites.CallsThatCanReach(typeof(TransactionBoundaryTests).Assembly, typeof(DbContext), saveMethods),
            call => call.Owner == typeof(TransactionBoundaryTests).FullName
                && call.Method == nameof(DbContext.SaveChangesAsync));
    }

    private static bool FixesItsDatabase(CallSites.Call call) =>
        call.Owner == DbContextClass && call.OwnerMethod == call.Method && call.DeclaringType != DbContextClass;

    [Fact]
    public void Only_unit_of_work_and_idempotency_store_open_transactions()
    {
        var calls = Production.SelectMany(CallSites.Calls)
            .Where(call => IsTransactionCall(call) || call.DeclaringType == FileDispatchDevelopment)
            .ToArray();
        var transactions = calls.Where(IsTransactionCall).ToArray();
        var owners = transactions
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        // M2.8: el arranque local de Aspire serializa roles y permisos bajo un lock de transacción, fuera de EF.
        var setup = Assert.Single(calls, call => call.DeclaringType == FileDispatchDevelopment && call.Method == "PrepareAsync");
        Assert.Equal("ArquitecturaBaseMultitenant.Infrastructure.Queues.FileDispatchHost", setup.Owner);
        Assert.Equal(["BeginTransactionAsync", "CommitAsync"],
            transactions.Where(call => call.Owner == FileDispatchDevelopment).Select(call => call.Method));

        var declared = new HashSet<string>(StringComparer.Ordinal)
        {
            UnitOfWorkClass, IdempotencyStore, CapabilityReadOnlyScope, FileDispatchDevelopment,
        };
        ContributeFormsTransactionOwners(declared);
        Assert.Equal(declared.Order(StringComparer.Ordinal), owners.Order(StringComparer.Ordinal));

        Assert.True(IsTransactionCall(new CallSites.Call("Rogue", "System.Data.Common.DbConnection",
            "BeginTransactionAsync", 1)));
    }

    [Fact]
    public void Ef_bulk_writes_require_an_explicit_exception()
    {
        var calls = Production.SelectMany(CallSites.Calls)
            .Where(IsEfBulkWrite)
            .ToArray();

        // E3b: LoginMethod es identidad técnica sin auditoría ni soft-delete.
        // Solo esta operación retira el principal antes del índice parcial inmediato;
        // exige la UoW y la prueba real cubre cambio de principal/rollback.
        var allowed = new HashSet<(string Owner, string Method)>
        {
            ("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories.LoginMethodRepository", "ExecuteUpdateAsync"),
            ("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories.ConversationTopicStore`2", "ExecuteUpdateAsync"),
        };
        ContributeFormsBulkWrites(allowed);
        ContributeWhatsAppBulkWrites(allowed);
        Assert.Equal(
            allowed.OrderBy(call => call.Owner, StringComparer.Ordinal).ThenBy(call => call.Method, StringComparer.Ordinal),
            calls.Select(call => (call.Owner, call.Method))
                .OrderBy(call => call.Owner, StringComparer.Ordinal).ThenBy(call => call.Method, StringComparer.Ordinal));
        Assert.True(IsEfBulkWrite(new CallSites.Call("Rogue",
            "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions", "ExecuteDeleteAsync", 2)));
    }

    [Fact]
    public void Only_the_own_scope_helper_fills_hybrid_cache()
    {
        var calls = Production.SelectMany(CallSites.Calls).Where(IsCacheFill).ToArray();
        var owners = calls.Select(call => call.Owner).Distinct(StringComparer.Ordinal).ToArray();

        // El helper abre un scope y una conexión propios antes de leer para llenar HybridCache.
        Assert.Equal([CacheExtensions], owners);
        Assert.Empty(CacheFillViolations(calls));

        var control = CallSites.Calls(typeof(TransactionBoundaryTests).Assembly)
            .Where(call => call.Owner == typeof(TransactionBoundaryTests).FullName
                && call.OwnerMethod == nameof(RogueCacheFillAsync))
            .ToArray();
        Assert.Contains(control, IsCacheFill);
        Assert.Equal([typeof(TransactionBoundaryTests).FullName!], CacheFillViolations(control));
        Assert.Equal(["Rogue"], CacheFillViolations(
        [
            new CallSites.Call("Rogue", typeof(HybridCache).FullName!, "GetOrCreateAsync", 5),
        ]));
    }

    [Fact]
    public void Unit_of_work_contract_has_one_explicit_save_boundary()
    {
        var method = Assert.Single(typeof(IUnitOfWork).GetMethods());
        Assert.Equal(nameof(IUnitOfWork.ExecuteInTransactionAsync), method.Name);
        Assert.True(method.IsGenericMethodDefinition);
        Assert.Equal(["OnSuccess", "OnAnyResult"], Enum.GetNames<CommitPolicy>());
    }

    private static IEnumerable<MethodInfo> PublicServiceMethods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName);

    private static bool IsUnitOfWorkExecuteInTransaction(string declaringType, string methodName) =>
        methodName == nameof(IUnitOfWork.ExecuteInTransactionAsync)
        && (declaringType == typeof(IUnitOfWork).FullName || declaringType == UnitOfWorkClass);

    private static IEnumerable<Type> Receivers(IEnumerable<Type> types) => types
        .Where(type => type.IsClass && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        .Where(type => type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Any(constructor => constructor.GetParameters()
                .Any(parameter => parameter.ParameterType == typeof(IUnitOfWork)
                    || parameter.ParameterType.FullName == UnitOfWorkClass)));

    private static bool IsService(string owner) =>
        Production.Select(assembly => assembly.GetType(owner)).OfType<Type>().Any(IsService);

    private static bool IsService(Type type) =>
        ApplicationNamespaceShape.IsServices(type)
        && type.GetInterfaces().Any(ApplicationNamespaceShape.IsServiceContract);

    private static string[] ConcreteUseViolations(IEnumerable<string> owners) =>
        [.. owners.Where(owner => owner is not (UnitOfWorkClass or Registration))];

    // Cada módulo quitable aporta los suyos en su propio método parcial: un módulo retirado no deja referencias.
    static partial void ContributeFormsTransactionOwners(HashSet<string> owners);
    static partial void ContributeFormsBulkWrites(HashSet<(string Owner, string Method)> operations);
    static partial void ContributeWhatsAppBulkWrites(HashSet<(string Owner, string Method)> operations);

    private static bool IsTransactionCall(CallSites.Call call) =>
        call.Method is "BeginTransaction" or "BeginTransactionAsync"
            or "Commit" or "CommitAsync" or "CommitTransaction" or "CommitTransactionAsync"
            or "Rollback" or "RollbackAsync" or "RollbackTransaction" or "RollbackTransactionAsync"
        && (call.DeclaringType.StartsWith("Microsoft.EntityFrameworkCore.Storage.", StringComparison.Ordinal)
            || call.DeclaringType.StartsWith("Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade", StringComparison.Ordinal)
            || call.DeclaringType.StartsWith("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions", StringComparison.Ordinal)
            || call.DeclaringType.StartsWith("System.Data.Common.Db", StringComparison.Ordinal)
            || call.DeclaringType.StartsWith("Npgsql.Npgsql", StringComparison.Ordinal));

    private static bool IsEfBulkWrite(CallSites.Call call) =>
        call.DeclaringType == "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions"
        && call.Method is "ExecuteUpdate" or "ExecuteUpdateAsync" or "ExecuteDelete" or "ExecuteDeleteAsync";

    private static bool IsCacheFill(CallSites.Call call) =>
        call.DeclaringType == typeof(HybridCache).FullName
        && call.Method is "GetOrCreateAsync" or "SetAsync";

    private static string[] CacheFillViolations(IEnumerable<CallSites.Call> calls) =>
        [.. calls.Where(IsCacheFill)
            .Where(call => call.Owner != CacheExtensions)
            .Select(call => call.Owner)
            .Distinct(StringComparer.Ordinal)];

#pragma warning disable CA1812 // Casos de control que se leen por reflexión/IL, nunca se instancian.
    private sealed class RogueReceiver(IUnitOfWork unitOfWork)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
    }

    private sealed class Ledger : DbContext
    {
        public Task<int> SaveOnceAsync() => SaveChangesAsync();
    }

    private sealed class TransactionProbeService(IUnitOfWork unitOfWork, TimeProvider clock)
    {
        public Task<Result> ReadOnlyAsync()
        {
            _ = clock.GetUtcNow();
            return Task.FromResult(Result.Success());
        }

        public Task<Result> SingleViaOperationLogAsync() =>
            OperationLog.RunAsync(NullLogger.Instance, clock, "ProbeSingle", () =>
                unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, CancellationToken.None));

        public async Task<Result> ExclusiveBranchesAsync(bool firstBranch, CancellationToken ct)
        {
            if (firstBranch)
            {
                return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            }

            return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
        }

        public async Task<Result> TwoSequentialAsync(CancellationToken ct)
        {
            await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
        }

        public Task<Result> IndirectThroughPrivateHelperAsync(CancellationToken ct) =>
            OperationLog.RunAsync(NullLogger.Instance, clock, "ProbeIndirect", async () =>
            {
                await PrivateWriteAsync(ct);
                return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            });

        public async Task<Result> InsideLoopAsync(IReadOnlyList<int> items, CancellationToken ct)
        {
            foreach (var _ in items)
            {
                await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            }

            return Result.Success();
        }

        public async Task<Result> FallbackInCatchAfterTransactionAsync(CancellationToken ct)
        {
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            }
            catch (InvalidOperationException)
            {
                return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            }
        }

        // Async que se llama a sí mismo después de su transacción: la vuelta comparte camino con ella.
        public async Task<Result> RecursiveAsync(int remaining, CancellationToken ct)
        {
            await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            if (remaining > 0)
            {
                await RecursiveAsync(remaining - 1, ct);
            }

            return Result.Success();
        }

        // La vuelta retorna sin pasar por la transacción de este nivel: corre una sola en toda la recursión.
        public async Task<Result> RecursionBeforeSingleTransactionAsync(int remaining, CancellationToken ct)
        {
            if (remaining > 0)
            {
                return await RecursionBeforeSingleTransactionAsync(remaining - 1, ct);
            }

            return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
        }

        // Recursión mutua sincrónica: A → B → A, con la transacción en B.
        public Task<Result> MutualAAsync(int remaining, CancellationToken ct) => MutualBAsync(remaining, ct);

        public Task<Result> MutualBAsync(int remaining, CancellationToken ct)
        {
            var write = unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            return remaining > 0 ? MutualAAsync(remaining - 1, ct) : write;
        }

        public Task<Result> ListForEachAsync(List<int> items, CancellationToken ct)
        {
            items.ForEach(item => unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct));
            return Task.FromResult(Result.Success());
        }

        public async IAsyncEnumerable<Result> StreamedWritesAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
            yield return await unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
        }

        private Task<Result> PrivateWriteAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()), CommitPolicy.OnSuccess, ct);
    }
#pragma warning restore CA1812

    private static Task<Result> RogueCallAsync(IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success()),
            CommitPolicy.OnSuccess, cancellationToken);

    private static ValueTask RogueCacheFillAsync(HybridCache cache) => cache.SetAsync("control", 0);
}
