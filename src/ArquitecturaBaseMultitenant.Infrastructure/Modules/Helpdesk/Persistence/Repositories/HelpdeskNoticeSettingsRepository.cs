using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Elecciones propias por período y silencio de una participación. La primera escritura también toma el bloqueo.</summary>
internal sealed class HelpdeskNoticeSettingsRepository(ApplicationDbContext db, ITenantContext tenant,
    ILoginMethodRepository accounts, IMemberRepository members, IHelpdeskSyncRepository requests,
    IServiceNoticeAvailability availability) : IHelpdeskNoticeSettingsRepository
{
    public async Task<HelpdeskNoticePreferencesResponse?> ReadAsync(HelpdeskMemberAccess actor, Guid? requestId,
        bool forUpdate, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (!actor.CanRequest || actor.TenantId != tenantId || actor.PeriodId == Guid.Empty) return null;
        if (forUpdate)
        {
            db.RequireTransaction();
            // Mismo orden que al quitar a una persona. Aún sin fila de preferencias, dos altas se serializan.
            await accounts.LockUserAsync(actor.UserId, ct);
            await members.LockUserAsync(actor.UserId, ct);
            if (requestId is { } id && await requests.LockAsync(id, ct) is null) return null;
        }

        // La consulta del canal puede demorarse. Decidimos el acceso al período y al pedido después de ella.
        var channel = await availability.ReadAsync(actor.UserId, ct);
        if (!await MemberDirectoryReader.ActiveNoticePeriods(db, tenantId)
            .AnyAsync(row => row.UserId == actor.UserId && row.PeriodId == actor.PeriodId, ct)) return null;

        HelpdeskParticipant? participant = null;
        if (requestId is { } request)
        {
            var mine = HelpdeskParticipationPolicy.Current(db, tenantId, actor);
            var participation = db.Set<HelpdeskParticipant>().Where(row => row.TenantId == tenantId &&
                row.RequestId == request && row.UserId == actor.UserId && row.PeriodId == actor.PeriodId &&
                mine.Any(own => own.RequestId == row.RequestId && own.Request.Status != HelpdeskRequestStatus.Deleted));
            participant = await (forUpdate ? participation.AsTracking() : participation.AsNoTracking()).SingleOrDefaultAsync(ct);
            if (participant is null) return null;
        }

        var choices = db.Set<HelpdeskNoticePreference>().Where(row => row.TenantId == tenantId &&
            row.UserId == actor.UserId && row.PeriodId == actor.PeriodId);
        var settings = await (forUpdate && requestId is null ? choices.AsTracking() : choices.AsNoTracking())
            .SingleOrDefaultAsync(ct);
        return Response(settings, participant, channel);
    }

    private static HelpdeskNoticePreferencesResponse Response(HelpdeskNoticePreference? settings,
        HelpdeskParticipant? participant, ServiceNoticeAvailability channel) =>
        new(settings?.Reply ?? false, settings?.Resolution ?? false, settings?.Reopening ?? false,
            settings?.Version ?? 0, channel.PhoneVerified, channel.WhatsappAvailable, channel.WindowOpen,
            channel.TemplateAvailable, participant?.MutedUntilUtc, participant?.Version);

    public IVersioned SetChoices(HelpdeskMemberAccess actor, HelpdeskNoticeChoices choices)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        if (actor.TenantId != tenantId) throw new InvalidOperationException("Unexpected organization.");
        var preferences = db.Set<HelpdeskNoticePreference>();
        var current = preferences.Local.SingleOrDefault(row => row.TenantId == tenantId &&
            row.UserId == actor.UserId && row.PeriodId == actor.PeriodId);
        if (current is null)
        {
            current = HelpdeskNoticePreference.Create(actor.UserId, actor.PeriodId, choices.Reply, choices.Resolution, choices.Reopening);
            preferences.Add(current);
        }
        else current.Change(choices.Reply, choices.Resolution, choices.Reopening);
        return current;
    }

    public void SetMute(HelpdeskMemberAccess actor, Guid requestId, DateTime? untilUtc)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        db.Set<HelpdeskParticipant>().Local.Single(row => row.TenantId == tenantId && row.TenantId == actor.TenantId &&
            row.RequestId == requestId && row.UserId == actor.UserId && row.PeriodId == actor.PeriodId).SetMute(untilUtc);
    }
}
