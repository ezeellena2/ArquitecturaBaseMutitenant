using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Relee el chat operativo y la identidad central por separado. No trae mensajes, claves ni nombres de terceros.</summary>
internal sealed class WhatsAppAssistantAccessReader(ApplicationDbContext db, ITenantContext tenant, IMemberReader members,
    IUserLookup accounts, WhatsAppAssistantChatReader chats, TimeProvider clock) : IWhatsAppAssistantAccessReader
{
    public async Task<WhatsAppAssistantAccessRow?> FindAsync(Guid chatId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        var chat = await chats.FindAsync(chatId, ct);
        if (chat?.MemberUserId is not { } account || chat.Attended || tenant.TenantId != organization
            || await members.FindByUserIdAsync(account, ct) is not
            { Status: MemberStatus.Active, UserStatus: UserStatus.Active, PeriodId: { } period } member
            || member.TenantId != organization || member.UserId != account
            || await accounts.FindMethodAsync(LoginMethodType.Phone, chat.WaId, ct) is not { VerifiedAtUtc: { } verified } phone
            || phone.UserId != account) return null;

        var allowed = await AllowedAtAsync(chatId, account, period, phone.MethodId, ct);
        if (allowed is not { } granted || granted < verified) return null;

        var coexistence = await db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(row => row.OrganizationId == organization && row.Id == chat.ChannelId)
            .Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, clock.GetUtcNow().UtcDateTime))
            .Select(row => (bool?)row.Coexistence).SingleOrDefaultAsync(ct);
        return coexistence is { } shared && tenant.TenantId == organization
            ? new(new(organization, chatId, account, period, phone.MethodId, granted), chat.Attended, shared) : null;
    }

    private async Task<DateTime?> AllowedAtAsync(Guid chatId, Guid account, Guid period, Guid phoneId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        // Un vínculo, incluso al cortar, es la única fuente. No rescatar un permiso de Empresa anterior.
        var link = await db.Set<WhatsAppConversationLink>().AsNoTracking()
            .Where(row => row.BusinessTenantId == organization && row.ChatId == chatId)
            .Select(row => new { row.AccountId, row.AssistantAllowedAtUtc }).SingleOrDefaultAsync(ct);
        if (link is not null) return link.AccountId == account ? link.AssistantAllowedAtUtc : null;
        return await db.Set<WhatsAppMemberAssistantAccess>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.UserId == account && row.PeriodId == period && row.PhoneId == phoneId)
            .Select(row => (DateTime?)row.AllowedAtUtc).SingleOrDefaultAsync(ct);
    }
}
