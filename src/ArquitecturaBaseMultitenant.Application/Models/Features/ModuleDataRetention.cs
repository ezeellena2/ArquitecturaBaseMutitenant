using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Identifica un apagado efectivo. Un turno viejo no identifica el siguiente apagado.</summary>
internal sealed record ModuleDataCycle(Guid TenantId, string Key, Guid CycleId)
{
    internal bool IsValid => TenantId != Guid.Empty && !string.IsNullOrWhiteSpace(Key) && CycleId != Guid.Empty;
}

internal enum ModuleDataStep { Wait, Notify, AlertPlatform, StartBatch, ContinueBatch, Cancel, Ignore }

/// <summary>Hechos persistibles del ciclo. El aviso cuenta al aceptarse, no al encolarse.</summary>
internal sealed record ModuleDataRetention(ModuleDataCycle Cycle, DateTime LostAtUtc, ModuleRetentionPeriods Periods)
{
    internal DateTime NoticeDueAtUtc => LostAtUtc.AddDays(Periods.RetentionDays - Periods.NoticeDays);
    internal DateTime? NoticeAcceptedAtUtc { get; init; }
    internal bool NoticeImpossible { get; init; }
    internal bool FirstBatchCommitted { get; init; }
    internal bool Cancelled { get; init; }
    internal DateTime? PurgeAtUtc => NoticeAcceptedAtUtc is { } accepted
        ? (accepted > NoticeDueAtUtc ? accepted : NoticeDueAtUtc).AddDays(Periods.NoticeDays) : null;
}
