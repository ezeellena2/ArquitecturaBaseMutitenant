using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Notifications;

internal sealed class LiveNoticeOutbox(ApplicationDbContext context, IAfterCommit afterCommit, RedisLiveNoticeHub hub)
    : ILiveNoticeOutbox
{
    private Guid _transactionId;
    private Dictionary<(LiveNoticeAddress Address, LiveNoticeKind Topic, Guid? CompanyId), LiveNoticeDelivery> _pending = [];

    public void Add(LiveNoticeAddress address, LiveNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (!Enum.IsDefined(address.Audience)
            || (address.Audience == LiveNoticeAudience.Platform) != (address.Id == Guid.Empty))
        {
            throw new ArgumentException("Invalid live notice address.", nameof(address));
        }

        if (!Enum.IsDefined(notice.Kind) || notice.Id == Guid.Empty || notice.CompanyId == Guid.Empty)
        {
            throw new ArgumentException("Invalid live notice.", nameof(notice));
        }

        var tx = context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Live notices require an active unit of work.");
        if (_transactionId != tx.TransactionId)
        {
            _transactionId = tx.TransactionId;
            _pending = [];
            var batch = _pending;
            // El cambio ya quedó guardado, aunque quien lo pidió haya cerrado la conexión.
            afterCommit.Add(_ => Task.WhenAll(batch.Values.Select(delivery => hub.PublishAsync(delivery.Address, delivery.Notice))));
        }

        // Las pantallas releen por tema y alcance. Una actualización masiva solo requiere un aviso por empresa y tema.
        _pending[(address, notice.Kind, notice.CompanyId)] = new LiveNoticeDelivery(address, notice);
    }
}
