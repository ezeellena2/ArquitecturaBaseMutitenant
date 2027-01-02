using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Vuelve a entrar en una consulta abierta y encuentra sus casos. Junta los lectores de los módulos con lo que dice la cola, y deja afuera las
/// funciones de un módulo apagado en la organización.
/// </summary>
internal sealed class WorkCaseResolver(WorkCaseScopeVerifier seals, PlatformActionGuard guard, IQueuedWorkCaseReader queue,
    IEnumerable<IStuckWorkCaseReader> readers, IPlatformTenantFeatureAvailability modules, IWorkCaseFollowUpRepository followUps,
    TimeProvider clock)
{
    internal async Task<Result<Lease>> EnterAsync(string? reference, string permission, CancellationToken ct)
    {
        if (seals.Open(reference) is not { } scope) return WorkCaseErrors.NotFound;
        if (scope.TenantId is not { } tenantId) return new Lease(scope, null);
        var entered = await guard.ReenterBusinessAsync(tenantId, permission, ct);
        if (entered.IsSuccess) return new Lease(scope, entered.Value);
        return entered.Error == TenantErrors.NotFound ? WorkCaseErrors.NotFound : entered.Error;
    }

    internal async Task<IReadOnlyList<(WorkFunction Function, WorkCaseRow Case)>> ListAsync(WorkCaseScope scope, CancellationToken ct)
    {
        var (window, reconciled) = await ContextAsync(scope, ct);
        var functions = await FunctionsAsync(scope, ct);
        var rows = new List<WorkCaseRow>();
        var own = new HashSet<string>(StringComparer.Ordinal);
        if (scope.TenantId is { } tenantId)
        {
            foreach (var reader in readers.Where(reader => functions.ContainsKey(reader.FunctionKey)))
            {
                own.Add(reader.FunctionKey);
                rows.AddRange(await reader.ListAsync(tenantId, window, reconciled, ct));
            }
        }

        rows.AddRange((await queue.ListAsync(scope.TenantId, [.. functions.Keys.Where(key => !own.Contains(key))], null, window, ct)).Select(Case));
        return [.. rows.Select(row => (functions[row.FunctionKey], row))];
    }

    internal async Task<Result<(WorkFunction Function, WorkCaseEvidenceRow Evidence)>> FindAsync(WorkCaseScope scope, string caseRef,
        int skipParts, int takeParts, CancellationToken ct)
    {
        var located = await LocateAsync(scope, caseRef, ct);
        if (located.IsFailure) return located.Error;
        var (function, caseId) = located.Value;
        var evidence = await ReadAsync(scope, function.Key, caseId, skipParts, takeParts, ct);
        return evidence is null ? WorkCaseErrors.NotFound : (function, evidence);
    }

    /// <summary>Abre la referencia y comprueba que la función siga instalada y prendida. Va antes de la transacción: consulta los módulos.</summary>
    internal async Task<Result<(WorkFunction Function, Guid CaseId)>> LocateAsync(WorkCaseScope scope, string caseRef, CancellationToken ct) =>
        seals.Open<WorkCaseKey>(scope, caseRef) is { } key && (await FunctionsAsync(scope, ct)).TryGetValue(key.CaseFunction, out var function)
            ? (function, key.CaseId) : WorkCaseErrors.NotFound;

    /// <summary>La evidencia como está ahora, solo desde la base.</summary>
    internal async Task<WorkCaseEvidenceRow?> ReadAsync(WorkCaseScope scope, string functionKey, Guid caseId, int skipParts, int takeParts,
        CancellationToken ct)
    {
        var (window, reconciled) = await ContextAsync(scope, ct);
        var reader = scope.TenantId is null ? null : readers.SingleOrDefault(item => item.FunctionKey == functionKey);
        if (reader is not null)
            return await reader.FindAsync(scope.TenantId!.Value, caseId, window, reconciled, skipParts, takeParts, ct);
        return (await queue.ListAsync(scope.TenantId, [functionKey], caseId, window, ct)).SingleOrDefault() is { } row
            ? new(Case(row), null, History(row)) : null;
    }

    private static WorkCaseRow Case(QueuedWorkCaseRow row) => new(row.Id, row.FunctionKey, WorkStatePolicy.Dispatch(row.Kind), row.SinceUtc);

    private static List<WorkCaseStepRow> History(QueuedWorkCaseRow row)
    {
        var history = new List<WorkCaseStepRow> { new(row.InsertedAtUtc, "Requested") };
        if (row.PublishedAtUtc is { } published) history.Add(new(published, "Published"));
        history.Add(new(row.ChangedAtUtc ?? row.SinceUtc, row.Kind));
        return history;
    }

    private async Task<(StuckWorkWindow Window, IReadOnlyList<Guid> Reconciled)> ContextAsync(WorkCaseScope scope, CancellationToken ct)
    {
        var window = StuckWorkPolicy.Window(clock.GetUtcNow().UtcDateTime);
        return (window, await followUps.ListResolvedAsync(scope.TenantId, window.WindowStartUtc, ct));
    }

    private async Task<Dictionary<string, WorkFunction>> FunctionsAsync(WorkCaseScope scope, CancellationToken ct)
    {
        var allowed = new Dictionary<string, WorkFunction>(StringComparer.Ordinal);
        foreach (var function in queue.Functions(platform: scope.TenantId is null).Select(row => row.Function))
        {
            if (scope.TenantId is { } tenantId && function.RequiredFeature is { } feature
                && !await modules.IsBusinessModuleEnabledAsync(tenantId, feature, ct)) continue;
            allowed.Add(function.Key, function);
        }
        return allowed;
    }

    /// <summary>Mientras vive, las lecturas corren adentro de la organización. Una consulta de Plataforma no entra a ninguna.</summary>
    internal sealed class Lease(WorkCaseScope scope, IDisposable? entered) : IDisposable
    {
        internal WorkCaseScope Scope { get; } = scope;
        public void Dispose() => entered?.Dispose();
    }
}
