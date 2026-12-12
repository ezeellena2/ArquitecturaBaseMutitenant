using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Lee solo los vínculos de la cuenta y el número público de cada organización ya autorizada.</summary>
internal sealed class PersonalWhatsAppChatReader(ApplicationDbContext context, ITenantContext tenant, IServiceScopeFactory scopes)
    : IPersonalWhatsAppChatReader
{
    public async Task<IReadOnlyList<PersonalWhatsAppChatLinkRow>> ListLinksAsync(Guid accountId, Guid[] organizationIds, CancellationToken ct)
    {
        if (organizationIds.Length == 0) return [];
        var consumerId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppConversationLink>().AsNoTracking()
            .Where(link => link.ConsumerTenantId == consumerId && link.AccountId == accountId && organizationIds.Contains(link.BusinessTenantId))
            .GroupBy(link => link.BusinessTenantId)
            .Select(group => group.OrderBy(link => link.State).ThenByDescending(link => link.LastInboundAtUtc ?? link.LinkedAtUtc)
                .ThenBy(link => link.Id).Select(link => new PersonalWhatsAppChatLinkRow(link.Id, link.BusinessTenantId, link.State,
                    link.LastInboundAtUtc, link.DisplayNumber)).First())
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListConnectedNumbersAsync(Guid[] organizationIds, DateTime nowUtc, CancellationToken ct)
    {
        if (organizationIds.Length == 0) return new Dictionary<Guid, string>();
        var numbers = await context.Set<WhatsAppChannel>().AsNoTracking().Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, nowUtc))
            .Where(channel => channel.OrganizationId != null && organizationIds.Contains(channel.OrganizationId.Value) && channel.DisplayNumber != null)
            .GroupBy(channel => channel.OrganizationId!.Value)
            .Select(group => group.OrderBy(channel => channel.ConnectedAtUtc).ThenBy(channel => channel.Id)
                .Select(channel => new { OrganizationId = channel.OrganizationId!.Value, Number = channel.DisplayNumber! }).First())
            .ToArrayAsync(ct);
        return numbers.ToDictionary(row => row.OrganizationId, row => row.Number);
    }

    public Task<PersonalWhatsAppChatProofTargetRow?> FindProofTargetAsync(Guid accountId, Guid linkId, CancellationToken ct)
    {
        var consumerId = tenant.RequiredTenantId;
        return context.Set<WhatsAppConversationLink>().AsNoTracking()
            .Where(link => link.ConsumerTenantId == consumerId && link.AccountId == accountId && link.Id == linkId)
            .Select(link => new PersonalWhatsAppChatProofTargetRow(link.BusinessTenantId, link.ChatId)).SingleOrDefaultAsync(ct);
    }

    public async Task<string?> FindChatPhoneAsync(PersonalWhatsAppChatProofTargetRow target, CancellationToken ct)
    {
        // El contexto de la petición conserva el espacio personal. La organización ya fue autorizada por el guard.
        await using var scope = scopes.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(target.OrganizationId);
        var organization = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await organization.Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.Id == target.ChatId && chat.TenantId == target.OrganizationId)
            .Select(chat => chat.WaId).SingleOrDefaultAsync(ct);
    }
}
