using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Guarda una página y su única continuación en la misma transacción. La fila adicional indica si queda otra página.</summary>
internal sealed class FormActivationWriter(IFormPublicationRepository publications, IFormActionRepository executions,
    IEnumerable<IFormActionEffect> effects, FormActionTurnWriter turns, IMessageQueue queue, TimeProvider clock)
{
    private const int PageSize = 100;

    internal async Task StartAsync(Guid tenantId, CancellationToken ct)
    {
        var activatedAtUtc = clock.GetUtcNow().UtcDateTime;
        var last = await publications.LastOpenWorkIdAsync(activatedAtUtc, ct);
        var first = new ResumeFormActivation(tenantId, activatedAtUtc, last is null ? null : Guid.Empty,
            last ?? Guid.Empty, Guid.Empty);
        await WritePageAsync(first, ct);
    }

    internal async Task WritePageAsync(ResumeFormActivation page, CancellationToken ct)
    {
        var publication = page.AfterPublicationId is { } workId
            ? await QueuePublicationsAsync(page.ActivatedAtUtc, workId, page.LastPublicationId, ct) : null;
        var action = page.AfterActionId is { } actionId
            ? await WakeActionsAsync(page.ActivatedAtUtc, actionId, ct) : null;
        if (publication is not null || action is not null)
            await queue.SendAsync(page with { AfterPublicationId = publication, AfterActionId = action }, ct);
    }

    private async Task<Guid?> QueuePublicationsAsync(DateTime activatedAtUtc, Guid after, Guid through, CancellationToken ct)
    {
        var works = await publications.ListOpenWorkPageAsync(activatedAtUtc, after, through, PageSize + 1, ct);
        foreach (var work in works.Take(PageSize))
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var delay = work.NextCheckAtUtc is { } due && due > nowUtc ? due - nowUtc : TimeSpan.Zero;
            await queue.SendAsync(new ExecuteFormPublication(work.Id), delay, ct);
        }

        return works.Count > PageSize ? works[PageSize - 1].Id : null;
    }

    private async Task<Guid?> WakeActionsAsync(DateTime activatedAtUtc, Guid after, CancellationToken ct)
    {
        var kinds = effects.Select(effect => effect.Kind).ToArray();
        if (kinds.Length == 0) return null;

        var dormant = await executions.ListDormantPageAsync(activatedAtUtc, kinds, after, PageSize + 1, ct);
        var turn = await turns.WakeDormantAsync(dormant.Take(PageSize), ct);
        if (after == Guid.Empty && turn is null && await executions.FindNextDueAtUtcAsync(ct) is { } due)
        {
            var delay = due - clock.GetUtcNow().UtcDateTime;
            await turns.SendTurnAsync(ct, delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
        }

        return dormant.Count > PageSize ? dormant[PageSize - 1] : null;
    }
}
