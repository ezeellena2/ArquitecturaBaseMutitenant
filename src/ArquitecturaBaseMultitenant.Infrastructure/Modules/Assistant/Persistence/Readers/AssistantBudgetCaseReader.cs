using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;

/// <summary>
/// Los avisos del tope del mes que no salieron. La tabla es global: se filtra por la organización, y las entregas se buscan siempre por su aviso.
/// No muestra montos ni quién lo recibiría.
/// </summary>
internal sealed class AssistantBudgetCaseReader(ApplicationDbContext context) : IStuckWorkCaseReader
{
    public string FunctionKey => "assistant.budget";

    public async Task<IReadOnlyList<WorkCaseRow>> ListAsync(Guid tenantId, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        CancellationToken ct) =>
        [.. (await Waiting(tenantId, window).Take(window.Limit).ToListAsync(ct)).Select(Case)
            .OrderByDescending(row => row.SinceUtc).ThenByDescending(row => row.Id)];

    public async Task<WorkCaseEvidenceRow?> FindAsync(Guid tenantId, Guid id, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        int skipParts, int takeParts, CancellationToken ct)
    {
        if (await Waiting(tenantId, window).SingleOrDefaultAsync(alert => alert.Id == id, ct) is not { } alert) return null;
        var row = Case(alert);
        return new(row, new WorkCaseSummaryResponse
        {
            ThresholdPercent = alert.Threshold,
            Month = alert.Month,
            HasRecipient = await context.Set<AssistantBudgetDelivery>().AnyAsync(delivery => delivery.AlertId == id, ct),
        }, [new(row.SinceUtc, "Reached")]);
    }

    private IQueryable<AlertRow> Waiting(Guid tenantId, StuckWorkWindow window) =>
        from alert in context.Set<AssistantBudgetAlert>().AsNoTracking()
        join month in context.Set<AssistantBudgetMonth>().AsNoTracking() on alert.MonthId equals month.Id
        where alert.Scope == AssistantBudgetScope.Business && alert.OrganizationId == tenantId
            && month.StartUtc <= window.NowUtc && month.EndUtc > window.NowUtc
            && alert.EnqueuedAtUtc == null && alert.ExpiredAtUtc == null
        select new AlertRow { Id = alert.Id, Threshold = alert.Threshold, Month = month.Month };

    // El aviso no guarda cuándo se creó, pero su identificador es un Guid v7 y lo lleva adentro.
    private WorkCaseRow Case(AlertRow alert) => new(alert.Id, FunctionKey, WorkState.Late, CreatedAtUtc(alert.Id));

    private static DateTime CreatedAtUtc(Guid id)
    {
        var bytes = id.ToByteArray(bigEndian: true);
        long milliseconds = 0;
        for (var index = 0; index < 6; index++) milliseconds = (milliseconds << 8) | bytes[index];
        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
    }

    private sealed record AlertRow
    {
        public required Guid Id { get; init; }
        public required int Threshold { get; init; }
        public required DateOnly Month { get; init; }
    }
}
