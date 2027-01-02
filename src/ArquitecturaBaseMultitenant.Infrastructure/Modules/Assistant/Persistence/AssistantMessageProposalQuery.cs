using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

/// <summary>
/// La propuesta de cada mensaje con su estado guardado (ADR 0068 §8): una sola consulta para el historial (el lector de la
/// conversación) y para el mensaje del SSE (el repositorio del turno), así los dos traen lo mismo con el mismo filtro. Lo
/// demás («no disponible», «Sin confirmar») lo calcula el GET de la propuesta.
/// </summary>
internal static class AssistantMessageProposalQuery
{
    internal static async Task<IReadOnlyDictionary<Guid, AssistantMessageProposalResponse>> ListAsync(ApplicationDbContext db, Guid tenantId,
        Guid conversationId, Guid[] messageIds, IStructuredAuthoring authoring, CancellationToken ct)
    {
        if (messageIds.Length == 0) return new Dictionary<Guid, AssistantMessageProposalResponse>();
        var rows = await db.Set<AssistantProposal>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.ConversationId == conversationId && messageIds.Contains(row.MessageId))
            .Select(row => new { row.MessageId, row.Id, row.Kind, row.ActionId, row.ActionVersion, row.Content, row.State }).ToArrayAsync(ct);
        var projected = rows.ToDictionary(row => row.MessageId, row => AssistantMessageProposalResponse.From(
            row.Id, row.Kind, row.ActionId, row.ActionVersion, row.Content, row.State));
        var checks = projected.Values.Select(row => row.AuthoringCheck()).OfType<StructuredAuthoringStateCheck>().ToArray();
        if (checks.Length == 0) return projected;
        var visibility = (await authoring.InspectAsync(checks, ct)).ToDictionary(row => row.ProposalId);
        var awaiting = projected.Where(entry => entry.Value.State == AssistantProposalState.New
            && visibility.TryGetValue(entry.Value.Id, out var state) && state.Unavailable is null && state.CreatedId is null)
            .Select(entry => entry.Key).ToArray();
        var complete = await CompleteTurnIdsAsync(db, tenantId, conversationId, awaiting, ct);
        return projected.ToDictionary(entry => entry.Key, entry => Present(entry.Value, visibility, complete.GetValueOrDefault(entry.Key), authoring));
    }

    /// <summary>Las de un operador, siempre acciones: no hay borradores que mirar.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, AssistantMessageProposalResponse>> ListPlatformAsync(ApplicationDbContext db,
        Guid conversationId, Guid[] messageIds, CancellationToken ct)
    {
        if (messageIds.Length == 0) return new Dictionary<Guid, AssistantMessageProposalResponse>();
        var rows = await db.Set<PlatformAssistantProposal>().AsNoTracking()
            .Where(row => row.ConversationId == conversationId && messageIds.Contains(row.MessageId))
            .Select(row => new { row.MessageId, row.Id, row.Kind, row.ActionId, row.ActionVersion, row.State }).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.MessageId, row => AssistantMessageProposalResponse.From(
            row.Id, row.Kind, row.ActionId, row.ActionVersion, null, row.State));
    }

    private static async Task<Dictionary<Guid, Guid>> CompleteTurnIdsAsync(ApplicationDbContext db, Guid tenantId,
        Guid conversationId, Guid[] messages, CancellationToken ct)
    {
        if (messages.Length == 0) return [];
        return await db.Set<AssistantTurn>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.ConversationId == conversationId
                && row.Status == AssistantTurnStatus.Complete && messages.Contains(row.AssistantMessageId))
            .ToDictionaryAsync(row => row.AssistantMessageId, row => row.Id, ct);
    }

    private static AssistantMessageProposalResponse Present(AssistantMessageProposalResponse result,
        IReadOnlyDictionary<Guid, StructuredAuthoringAvailability> visibility, Guid turnId, IStructuredAuthoring authoring)
    {
        if (result.AuthoringCheck() is null) return result;
        var state = visibility.GetValueOrDefault(result.Id)
            ?? new StructuredAuthoringAvailability(result.Id, Unavailable: StructuredAuthoringUnavailable.Module);
        var shown = result.PresentPublic(state, authoring);
        return shown.State == AssistantProposalState.New && turnId != Guid.Empty ? shown with { TurnId = turnId } : shown;
    }
}
