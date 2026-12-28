using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Infrastructure.Identity.PersonalDataExportSource;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Lee solo la copia de «Mensajes» de la cuenta que vinculó el chat, sin consultar el dueño actual del número.
/// Las respuestas de formularios quedan fuera incluso si existe una tarjeta en la copia personal.
/// </summary>
internal sealed class WhatsAppDataExportSource(ApplicationDbContext context, ITenantScope scope, TimeProvider clock)
    : IAccountDataExportSource, IExportOrganizationSource
{
    private readonly PersonalDataExportSource _personal = new(context, scope);

    public Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct) =>
        _personal.WriteAsync(userId, writer, WriteSectionsAsync, ct);

    public IQueryable<Guid> OrganizationIds(Guid userId, Guid personalId) =>
        Linked(userId, personalId).Select(link => link.BusinessTenantId);

    private IQueryable<WhatsAppConversationLink> Linked(Guid userId, Guid personalId) =>
        _personal.Db.Set<WhatsAppConversationLink>().AsNoTracking()
            .Where(link => link.ConsumerTenantId == personalId && link.AccountId == userId
                && link.State == WhatsAppConversationLinkState.Linked);

    private async Task WriteSectionsAsync(Guid userId, Guid? personalId, Utf8JsonWriter writer, CancellationToken ct)
    {
        writer.WriteStartArray("messages");
        if (personalId is { } space)
        {
            var links = Linked(userId, space);
            Guid? after = null;
            while (true)
            {
                var ids = await links.Where(link => after == null || link.Id.CompareTo(after.Value) > 0)
                    .OrderBy(link => link.Id).Select(link => link.Id).Take(BatchSize).ToArrayAsync(ct);
                if (ids.Length == 0) break;
                await WriteMessagesAsync(links, ids, writer, ct);
                if (ids.Length < BatchSize) break;
                after = ids[^1];
            }
        }
        writer.WriteEndArray();
    }

    private async Task WriteMessagesAsync(IQueryable<WhatsAppConversationLink> links, Guid[] ids,
        Utf8JsonWriter writer, CancellationToken ct)
    {
        var cutoffs = WhatsAppLinkCutoff.Query(_personal.Db, ids, clock.GetUtcNow().UtcDateTime);
        var query = from link in links
                    join cutoff in cutoffs on link.Id equals cutoff.LinkId
                    join message in _personal.Db.Set<WhatsAppLinkedMessage>().AsNoTracking() on link.Id equals message.LinkId
                    where message.ConsumerTenantId == link.ConsumerTenantId && message.BusinessTenantId == link.BusinessTenantId
                        && message.CreatedAtUtc > cutoff.CutoffUtc && message.CreatedAtUtc >= link.LinkedAtUtc
                        && (message.FormCard == null || message.Direction == WhatsAppMessageDirection.Outbound)
                    select new
                    {
                        message.Id,
                        link.OrganizationName,
                        message.Direction,
                        message.CreatedAtUtc,
                        message.Text,
                        message.MediaKind,
                    };
        Guid? after = null;
        while (true)
        {
            var messages = await query.Where(row => after == null || row.Id.CompareTo(after.Value) > 0)
                .OrderBy(row => row.Id).Take(BatchSize).ToArrayAsync(ct);
            foreach (var row in messages)
            {
                writer.WriteStartObject();
                writer.WriteString("organization", row.OrganizationName);
                writer.WriteString("direction", row.Direction.ToString());
                writer.WriteString("createdAtUtc", row.CreatedAtUtc);
                writer.WriteString("text", row.Text);
                writer.WriteString("mediaKind", row.MediaKind?.ToString());
                writer.WriteEndObject();
            }
            await writer.FlushAsync(ct);
            if (messages.Length < BatchSize) break;
            after = messages[^1].Id;
        }
    }
}
