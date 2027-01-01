using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Comparte la transacción del historial. Un sobre por participante y episodio para los hechos nuevos.</summary>
internal sealed class HelpdeskNoticeIssuer(IHelpdeskNoticeDeliveryRepository recipients, IOutbox outbox,
    IOutboxValidityPolicy validity)
{
    internal async Task EnqueueAsync(Guid requestId, IReadOnlyList<HelpdeskFact> facts, DateTime nowUtc, CancellationToken ct)
    {
        if (facts.Count == 0) return;
        Guid? after = null;
        DateTime? expires = null;
        while (true)
        {
            var page = await recipients.ListAsync(requestId, after, nowUtc, ct);
            foreach (var member in page)
            {
                foreach (var episode in facts.Where(fact => member.Choices.Allows(fact.Kind)).GroupBy(fact => fact.Episode))
                {
                    expires ??= await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.AccountNoticesAndAlerts, nowUtc, ct);
                    var id = outbox.Enqueue(IHelpdeskNoticeDeliveryRepository.Channel, episode.Key.ToString("N"), member.UserId,
                        new OutboxEnqueueOptions(Destination: member.UserId.ToString("N"), DiscardAfterUtc: expires));
                    foreach (var fact in episode)
                        recipients.Add(HelpdeskNoticeDelivery.For(fact, member.UserId, member.PeriodId, id));
                }
            }
            if (page.Count < PagedRequest.MaxPageSize) return;
            after = page[^1].UserId;
        }
    }
}
