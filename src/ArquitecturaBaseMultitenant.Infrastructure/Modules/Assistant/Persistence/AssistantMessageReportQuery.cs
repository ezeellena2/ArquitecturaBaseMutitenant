using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

/// <summary>
/// El reporte de cada mensaje (ADR 0074, pilar 2): una sola consulta para el historial y para el mensaje del SSE, como la de las
/// propuestas, con su nombre en la cultura dada. Lo demás (columnas, filas, si sigue disponible) lo calcula el GET del reporte.
/// </summary>
internal static class AssistantMessageReportQuery
{
    internal static async Task<IReadOnlyDictionary<Guid, AssistantMessageReportResponse>> ListAsync(ApplicationDbContext db,
        AssistantReportTitleBuilder titles, CultureInfo culture, Guid tenantId, Guid conversationId, Guid[] messageIds, CancellationToken ct)
    {
        if (messageIds.Length == 0) return new Dictionary<Guid, AssistantMessageReportResponse>();
        var rows = await db.Set<AssistantReport>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.ConversationId == conversationId && messageIds.Contains(row.MessageId))
            .ToArrayAsync(ct);
        return rows.ToDictionary(row => row.MessageId, row => titles.Summary(row, culture));
    }

    internal static async Task<IReadOnlyDictionary<Guid, AssistantMessageReportResponse>> ListPlatformAsync(ApplicationDbContext db,
        AssistantReportTitleBuilder titles, CultureInfo culture, Guid conversationId, Guid[] messageIds, CancellationToken ct)
    {
        if (messageIds.Length == 0) return new Dictionary<Guid, AssistantMessageReportResponse>();
        var rows = await db.Set<PlatformAssistantReport>().AsNoTracking()
            .Where(row => row.ConversationId == conversationId && messageIds.Contains(row.MessageId)).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.MessageId, row => titles.Summary(row, culture));
    }
}
