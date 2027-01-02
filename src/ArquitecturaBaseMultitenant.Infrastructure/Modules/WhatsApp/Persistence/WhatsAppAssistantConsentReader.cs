using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Arma el estado visible con las mismas reglas que <see cref="WhatsAppAssistantAccessReader"/>: un vínculo es la única fuente si existe.</summary>
internal sealed class WhatsAppAssistantConsentReader(ApplicationDbContext db, ITenantContext tenant, IUserTenantAccessReader accesses, ILoginMethodReader methods,
    WhatsAppAssistantOrganizationScope organizations, IWhatsAppAssistantTurnReader history, IWhatsAppAssistantActionRepository actions) : IWhatsAppAssistantConsentReader
{
    public async Task<WhatsAppAssistantConsentMemberRow?> FindMemberAsync(Guid userId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        var period = await db.Members.AsNoTracking()
            .Where(row => row.TenantId == organization && row.UserId == userId && row.PeriodId != null
                && (row.Status == MemberStatus.Active || row.Status == MemberStatus.Inactive))
            .Select(row => row.PeriodId).SingleOrDefaultAsync(ct);
        if (period is null) return null;

        var phones = await PhonesAsync(userId, ct);
        var grants = await db.Set<WhatsAppMemberAssistantAccess>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.UserId == userId && row.PeriodId == period).ToArrayAsync(ct);
        string[] numbers = [.. phones.Select(phone => phone.Value)];
        var chats = await db.Set<WhatsAppChat>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.Inbox == WhatsAppInbox.Internal && row.MemberUserId == userId && numbers.Contains(row.WaId))
            .OrderByDescending(row => row.LastMessageAtUtc).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.WaId, row.LastInboundAtUtc }).ToArrayAsync(ct);
        Guid[] ids = [.. chats.Select(chat => chat.Id)];
        var links = await db.Set<WhatsAppConversationLink>().AsNoTracking()
            .Where(row => row.BusinessTenantId == organization && row.AccountId == userId && ids.Contains(row.ChatId))
            .ToDictionaryAsync(row => row.ChatId, ct);
        var personal = (await accesses.ListForUserAsync(userId, ct)).Any(row => row is
        { Kind: TenantKind.Personal, TenantStatus: TenantStatus.Active, MemberStatus: MemberStatus.Active });

        var visible = new List<WhatsAppAssistantConsentPhone>(phones.Length);
        foreach (var phone in phones)
        {
            var own = chats.Where(chat => chat.WaId == phone.Value).ToArray();
            var linked = own.Select(chat => links.GetValueOrDefault(chat.Id)).OfType<WhatsAppConversationLink>().ToArray();
            var allowed = linked.Length > 0 ? linked.Max(link => link.AssistantAllowedAtUtc)
                : grants.SingleOrDefault(grant => grant.PhoneId == phone.Id)?.AllowedAtUtc;
            var waiting = own is [var latest, ..] ? await UnansweredAsync(history, actions, latest.Id, latest.LastInboundAtUtc, ct) : null;
            visible.Add(new(phone.Id, Ending(phone.Value), allowed >= phone.VerifiedAtUtc ? allowed : null, waiting,
                personal && linked.FirstOrDefault() is not { State: WhatsAppConversationLinkState.Linked }));
        }
        var former = grants.Where(grant => phones.All(phone => phone.Id != grant.PhoneId)).MaxBy(grant => grant.AllowedAtUtc);
        return new(visible, former?.Ending);
    }

    public Task<Guid?> FindAccountAsync(Guid memberId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return db.Members.AsNoTracking().Where(row => row.TenantId == organization && row.Id == memberId
                && (row.Status == MemberStatus.Active || row.Status == MemberStatus.Inactive))
            .Select(row => row.UserId).SingleOrDefaultAsync(ct);
    }

    public async Task<WhatsAppAssistantConsentLinkRow?> FindLinkAsync(Guid userId, Guid linkId, CancellationToken ct)
    {
        var personal = tenant.RequiredTenantId;
        var link = await db.Set<WhatsAppConversationLink>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.ConsumerTenantId == personal && row.AccountId == userId && row.Id == linkId, ct);
        if (link is null) return null;
        var chat = await organizations.ReadAsync(link.BusinessTenantId, async services =>
        {
            var found = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChat>().AsNoTracking()
                .Where(row => row.TenantId == link.BusinessTenantId && row.Id == link.ChatId && row.Inbox == WhatsAppInbox.Internal
                    && row.MemberUserId == userId)
                .Select(row => new { row.WaId, row.LastInboundAtUtc }).SingleOrDefaultAsync(ct);
            return found is null ? null : found with
            {
                LastInboundAtUtc = await UnansweredAsync(services.GetRequiredService<IWhatsAppAssistantTurnReader>(),
                    services.GetRequiredService<IWhatsAppAssistantActionRepository>(), link.ChatId, found.LastInboundAtUtc, ct),
            };
        });
        if (chat is null) return null;
        var phone = (await PhonesAsync(userId, ct)).SingleOrDefault(row => row.Value == chat.WaId);
        return new(link.BusinessTenantId, link.OrganizationName, link.State == WhatsAppConversationLinkState.Linked,
            phone is null ? null : Ending(phone.Value), phone is not null && link.AssistantAllowedAtUtc >= phone.VerifiedAtUtc
                ? link.AssistantAllowedAtUtc : null, chat.LastInboundAtUtc);
    }

    /// <summary>La misma regla con la que se retoma al permitirlo: lo que ya contestó el asistente o una persona no espera nada.</summary>
    private static async Task<DateTime?> UnansweredAsync(IWhatsAppAssistantTurnReader history, IWhatsAppAssistantActionRepository actions, Guid chatId,
        DateTime? lastInboundAtUtc, CancellationToken ct) =>
        lastInboundAtUtc is { } atUtc && await history.ListInboundAsync(chatId, atUtc, 10, ct) is [.., var last]
        && !await actions.HasAppliedTurnAsync(chatId, last.Id, ct) && !await history.HasPersonReplySinceAsync(chatId, last.AtUtc, ct) ? last.AtUtc : null;

    private async Task<Phone[]> PhonesAsync(Guid userId, CancellationToken ct) =>
        [.. (await methods.ListByUserIdAsync(userId, ct)).Where(row => row.Type == LoginMethodType.Phone && row.VerifiedAtUtc != null)
            .OrderByDescending(row => row.IsPrimary).ThenBy(row => row.VerifiedAtUtc).ThenBy(row => row.Id)
            .Select(row => new Phone(row.Id, row.Value, row.VerifiedAtUtc!.Value)).Take(WhatsAppFeature.MaxAccountPhones)];

    private static string Ending(string number) => number[^WhatsAppMemberAssistantAccess.EndingLength..];

    private sealed record Phone(Guid Id, string Value, DateTime VerifiedAtUtc)
    {
        public override string ToString() => nameof(Phone);
    }
}
