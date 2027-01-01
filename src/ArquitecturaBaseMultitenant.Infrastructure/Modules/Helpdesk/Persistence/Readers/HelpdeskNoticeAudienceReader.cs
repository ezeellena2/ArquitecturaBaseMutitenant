using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Revalida el período, la participación y el método telefónico en la lectura final del grupo reservado.</summary>
internal sealed class HelpdeskNoticeAudienceReader(ApplicationDbContext db, ITenantContext tenant, IPlatformTenantFeatureAvailability features,
    IPermissionService permissions, IRequestCacheGenerations generations) : IHelpdeskNoticeAudienceReader
{
    internal async Task<ServiceNoticeTarget?> FindAsync(Guid messageId, Guid userId, CancellationToken ct)
    {
        var id = tenant.RequiredTenantId;
        return await (from delivery in db.Set<HelpdeskNoticeDelivery>().AsNoTracking()
                      join fact in db.Set<HelpdeskFact>().AsNoTracking()
                          on new { delivery.TenantId, Id = delivery.FactId } equals new { fact.TenantId, fact.Id }
                      where delivery.TenantId == id && delivery.MessageId == messageId && delivery.UserId == userId
                          && fact.RequestId == delivery.RequestId
                      select new ServiceNoticeTarget(id, userId, delivery.PeriodId, delivery.RequestId, fact.Episode, messageId))
            .Distinct().SingleOrDefaultAsync(ct);
    }

    public async Task<HelpdeskNoticeAudienceRow?> ReadCurrentAsync(ServiceNoticeTarget target, Guid? phoneMethodId,
        CancellationToken ct)
    {
        var id = tenant.RequiredTenantId;
        if (id != target.TenantId || !await features.IsBusinessModuleEnabledAsync(id, HelpdeskFeature.Key, ct)) return null;
        generations.RefreshOnNextRead();
        var granted = await permissions.GetOrganizationPermissionsAsync(target.UserId, ct);
        if (!granted.Contains(Permissions.Helpdesk.Request)) return null;
        var member = new HelpdeskMemberAccess(id, target.UserId, target.PeriodId, true, false);
        var rows = await (from delivery in db.Set<HelpdeskNoticeDelivery>().AsNoTracking()
                          join fact in db.Set<HelpdeskFact>().AsNoTracking()
                              on new { delivery.TenantId, Id = delivery.FactId } equals new { fact.TenantId, fact.Id }
                          where delivery.TenantId == id && delivery.MessageId == target.MessageId && delivery.UserId == target.UserId
                              && delivery.PeriodId == target.PeriodId && delivery.RequestId == target.RequestId
                              && fact.RequestId == target.RequestId && fact.Episode == target.Episode
                          select new HelpdeskNoticeFact(fact.Id, id, fact.RequestId, fact.Episode, fact.Revision, fact.Kind,
                              fact.WithdrawnAtUtc != null)).ToListAsync(ct);
        if (rows.Count == 0) return null;
        var verifiedOwners = LoginMethodReader.VerifiedPhoneOwners(db, id, phoneMethodId);
        var current = await (from p in db.Set<HelpdeskParticipant>().AsNoTracking()
                             join s in db.Set<HelpdeskNoticePreference>().AsNoTracking()
                                 on new { p.TenantId, p.UserId, p.PeriodId } equals new { s.TenantId, s.UserId, s.PeriodId }
                             join r in db.Set<HelpdeskRequest>().AsNoTracking()
                                 on new { p.TenantId, Id = p.RequestId } equals new { r.TenantId, r.Id }
                             join org in db.Tenants.AsNoTracking() on p.TenantId equals org.Id
                             join m in MemberDirectoryReader.ActiveNoticePeriods(db, id)
                                 on new { p.UserId, p.PeriodId } equals new { m.UserId, m.PeriodId }
                             from message in db.OutboxMessages.AsNoTracking()
                             where p.TenantId == id && p.RequestId == target.RequestId && p.UserId == target.UserId
                                 && p.PeriodId == target.PeriodId && org.Status == TenantStatus.Active
                                 && message.Id == target.MessageId && message.TenantId == id && message.UserId == p.UserId
                                 && message.Channel == IHelpdeskNoticeDeliveryRepository.Channel
                             select new
                             {
                                 Scope = new HelpdeskRequestScope(id, r.AuthorId, r.AuthorPeriodId, r.Visibility, r.Status),
                                 p.MutedUntilUtc,
                                 Choices = new HelpdeskNoticeChoices(s.Reply, s.Resolution, s.Reopening),
                                 message.Status,
                                 org.Name,
                                 Verified = verifiedOwners.Contains(p.UserId),
                             }).SingleOrDefaultAsync(ct);
        if (current is null || phoneMethodId.HasValue && !current.Verified) return null;
        return new(target, member, current.Scope, true, true, current.MutedUntilUtc, current.Choices, current.Status,
            rows.Max(fact => fact.Revision), rows, current.Name,
            phoneMethodId is { } phone ? new ServiceNoticeRecipient(target.UserId, phone) : null);
    }
}
