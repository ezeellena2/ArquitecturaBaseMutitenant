using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.Deletion;

/// <summary>
/// Reemplaza la copia de la persona o fija su retención legal dentro del paso Personal de la baja. Cada fecha de retención deja su aviso
/// para reemplazarlas a esa hora.
/// </summary>
internal sealed class EngagementDeletionParticipant(ApplicationDbContext database, ITenantContext tenant,
    EngagementCopyDeletion copies, IMessageQueue queue) : AccountDeletionParticipant
{
    public override async Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        if (context.TenantKind != TenantKind.Personal || context.TenantId is not { } consumerTenantId) return;
        database.RequireTransaction();
        if (tenant.RequiredTenantId != consumerTenantId)
            throw new InvalidOperationException("Shared consumer deletion needs its personal tenant scope.");
        var retained = new HashSet<DateTime>();
        foreach (var entityType in copies.SharedTypes())
        {
            var policy = copies.RetentionFor(entityType.ClrType);
            var entityTypeKey = EngagementCopyDeletion.Key(entityType);
            var scheduled = await ListScheduledAsync(entityTypeKey, consumerTenantId, ct);
            foreach (var row in await copies.ReadConsumerRowsAsync(entityType.ClrType, consumerTenantId, ct))
            {
                var shared = (IConsumerBusinessShared)row;
                // El plazo fijado también rige si una versión posterior cambia o retira la política del módulo.
                if (scheduled.Contains((row.Id, shared.BusinessTenantId))) continue;
                if (policy is null)
                {
                    shared.ReplaceConsumerCopy();
                    continue;
                }

                var retainUntilUtc = context.NowUtc.Add(policy.RetentionPeriod);
                database.ConsumerDataRetentions.Add(ConsumerDataRetention.Schedule(entityTypeKey, row.Id,
                    consumerTenantId, shared.BusinessTenantId, policy.Reason, retainUntilUtc));
                retained.Add(retainUntilUtc);
            }
        }

        foreach (var retainUntilUtc in retained)
        {
            var notice = ProcessAccountDeletion.At(AccountDeletionStage.RetainedCopies, consumerTenantId, retainUntilUtc);
            await queue.SendAtAsync(notice, notice.DueUtc, context.NowUtc, ct);
        }
    }

    /// <summary>
    /// Las copias que ya tienen plazo, guardadas o en esta misma transacción. Se leen una vez por tabla: una persona puede tener miles, y
    /// buscar cada una no entraría en el plazo del aviso.
    /// </summary>
    private async Task<HashSet<(Guid EntityId, Guid BusinessTenantId)>> ListScheduledAsync(string entityTypeKey, Guid consumerTenantId, CancellationToken ct)
    {
        var scheduled = database.ConsumerDataRetentions.Local
            .Where(retention => retention.EntityTypeKey == entityTypeKey && retention.ConsumerTenantId == consumerTenantId)
            .Select(retention => (retention.EntityId, retention.BusinessTenantId)).ToHashSet();
        scheduled.UnionWith((await database.ConsumerDataRetentions.AsNoTracking()
            .Where(retention => retention.EntityTypeKey == entityTypeKey && retention.ConsumerTenantId == consumerTenantId)
            .Select(retention => new { retention.EntityId, retention.BusinessTenantId }).ToArrayAsync(ct))
            .Select(retention => (retention.EntityId, retention.BusinessTenantId)));
        return scheduled;
    }
}
