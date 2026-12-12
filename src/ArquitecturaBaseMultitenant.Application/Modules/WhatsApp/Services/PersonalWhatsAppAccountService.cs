using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>La zona de WhatsApp en «Mi cuenta», con los accesos de la cuenta autenticada.</summary>
internal sealed class PersonalWhatsAppAccountService(ICurrentUser user, PersonalWhatsAppMembershipResolver memberships,
    IPersonalWhatsAppChatReader reader, IRequestValidator validator,
    TimeProvider clock, ILogger<PersonalWhatsAppAccountService> logger) : IPersonalWhatsAppAccountService
{
    public Task<Result<PagedResult<PersonalWhatsAppChatResponse>>> ListAsync(PersonalWhatsAppChatListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PersonalWhatsAppChatResponse>>(logger, clock, "PersonalWhatsAppListChats", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (user.UserId is not { } accountId) return PagedResult.Empty<PersonalWhatsAppChatResponse>(request);

            var page = PagedResult.Slice(await memberships.ListAsync(accountId, ct), request);
            Guid[] ids = [.. page.Items.Select(org => org.TenantId)];
            var links = (await reader.ListLinksAsync(accountId, ids, ct)).ToDictionary(link => link.OrganizationId);
            var numbers = await reader.ListConnectedNumbersAsync([.. page.Items.Where(org => org.TenantStatus == TenantStatus.Active
                && !links.ContainsKey(org.TenantId)).Select(org => org.TenantId)],
                clock.GetUtcNow().UtcDateTime, ct);
            return page.Map(org => PersonalWhatsAppChatResponseBuilder.Describe(org, links.GetValueOrDefault(org.TenantId),
                numbers.GetValueOrDefault(org.TenantId)));
        });
}
