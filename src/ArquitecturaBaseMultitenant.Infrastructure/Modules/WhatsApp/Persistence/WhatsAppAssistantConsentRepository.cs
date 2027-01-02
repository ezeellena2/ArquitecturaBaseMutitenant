using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Toma primero el bloqueo de la cuenta, el mismo que toman la entrada de WhatsApp al crear el vínculo, la baja del miembro y el
/// cambio de teléfono. Recién con él lee el período, el teléfono y los dos lugares posibles del permiso.
/// </summary>
internal sealed class WhatsAppAssistantConsentRepository(ApplicationDbContext db, ITenantContext tenant, ICurrentUser user,
    ILoginMethodRepository accounts, IUserTenantAccessReader accesses, IWhatsAppConversationLinkRepository links,
    WhatsAppAssistantOrganizationScope organizations) : IWhatsAppAssistantConsentRepository
{
    public async Task<WhatsAppAssistantConsentTarget?> LockPhoneAsync(Guid phoneId, CancellationToken ct)
    {
        db.RequireTransaction();
        var organization = tenant.RequiredTenantId;
        if (user.UserId is not { } owner) return null;
        await accounts.LockUserAsync(owner, ct);
        if (await PeriodAsync(db, organization, owner, ct) is not { } period) return null;

        var phone = await db.LoginMethods.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == phoneId && row.UserId == owner && row.Type == LoginMethodType.Phone, ct);
        var grant = await db.Set<WhatsAppMemberAssistantAccess>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppMemberAssistantAccesses"
            WHERE "TenantId" = {organization} AND "UserId" = {owner} AND "PeriodId" = {period} AND "PhoneId" = {phoneId} FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (phone is null && grant is null) return null;

        var chats = phone is null ? [] : await db.Set<WhatsAppChat>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.Inbox == WhatsAppInbox.Internal && row.MemberUserId == owner && row.WaId == phone.Value)
            .OrderByDescending(row => row.LastMessageAtUtc).ThenBy(row => row.Id).Select(row => row.Id).ToArrayAsync(ct);
        var owned = chats.Length == 0 ? [] : await db.Set<WhatsAppConversationLink>().FromSqlInterpolated($"""
            SELECT * FROM engagement."WhatsAppConversationLinks"
            WHERE "BusinessTenantId" = {organization} AND "AccountId" = {owner} AND "ChatId" = ANY({chats}) ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        var link = owned.OrderBy(row => Array.IndexOf(chats, row.ChatId)).FirstOrDefault();
        var personal = link is not null || (await accesses.ListForUserAsync(owner, ct)).Any(row => row is
        { Kind: TenantKind.Personal, TenantStatus: TenantStatus.Active, MemberStatus: MemberStatus.Active });
        return new(organization, owner, period, phoneId, phone, link?.ChatId ?? (chats.Length == 0 ? null : chats[0]), link, grant, personal)
        {
            OtherLinks = [.. owned.Where(row => row != link)],
        };
    }

    public async Task<WhatsAppAssistantConsentTarget?> LockLinkAsync(Guid linkId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (user.UserId is not { } owner) return null;
        await accounts.LockUserAsync(owner, ct);
        if (await links.GetAsync(linkId, ct) is not { } link || link.AccountId != owner) return null;

        // La sesión sigue en Personal: del lado de la organización solo se leen el período y el número de ese chat.
        var member = await organizations.ReadAsync(link.BusinessTenantId, async services =>
        {
            var context = services.GetRequiredService<ApplicationDbContext>();
            var number = await context.Set<WhatsAppChat>().AsNoTracking()
                .Where(row => row.TenantId == link.BusinessTenantId && row.Id == link.ChatId
                    && row.Inbox == WhatsAppInbox.Internal && row.MemberUserId == owner)
                .Select(row => row.WaId).SingleOrDefaultAsync(ct);
            return (Number: number, Period: await PeriodAsync(context, link.BusinessTenantId, owner, ct));
        });
        if (member is not { Number: { } waId, Period: { } period }) return null;
        var phone = await db.LoginMethods.AsNoTracking()
            .SingleOrDefaultAsync(row => row.UserId == owner && row.Type == LoginMethodType.Phone && row.Value == waId, ct);
        return phone is null ? null
            : new(link.BusinessTenantId, owner, period, phone.Id, phone, link.ChatId, link, Grant: null, HasPersonalSpace: true);
    }

    public async Task<MemberPeriodRow?> LockMemberAsync(Guid memberId, CancellationToken ct)
    {
        db.RequireTransaction();
        var organization = tenant.RequiredTenantId;
        var account = await db.Members.AsNoTracking().Where(row => row.TenantId == organization && row.Id == memberId)
            .Select(row => row.UserId).SingleOrDefaultAsync(ct);
        if (account is not { } userId) return null;
        await accounts.LockUserAsync(userId, ct);
        return await db.Members.AsNoTracking()
            .Where(row => row.TenantId == organization && row.Id == memberId && row.UserId == userId && row.PeriodId != null
                && (row.Status == MemberStatus.Active || row.Status == MemberStatus.Inactive))
            .Select(row => new MemberPeriodRow(row.PeriodId!.Value, row.Id, userId, row.Status)).SingleOrDefaultAsync(ct);
    }

    public void Add(WhatsAppMemberAssistantAccess grant)
    {
        db.RequireTransaction();
        db.Set<WhatsAppMemberAssistantAccess>().Add(grant);
    }

    public void Remove(WhatsAppMemberAssistantAccess grant)
    {
        db.RequireTransaction();
        db.Set<WhatsAppMemberAssistantAccess>().Remove(grant);
    }

    private static Task<Guid?> PeriodAsync(ApplicationDbContext context, Guid organization, Guid owner, CancellationToken ct) =>
        context.Members.AsNoTracking()
            .Where(row => row.TenantId == organization && row.UserId == owner && row.Status == MemberStatus.Active)
            .Select(row => row.PeriodId).SingleOrDefaultAsync(ct);
}
