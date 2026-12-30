namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>La novedad no transporta el asunto, la respuesta ni la identidad de quien escribió.</summary>
public sealed record HelpdeskNoticeRow(Guid RequestId, Guid Episode, long Revision, DateTime OccurredAtUtc);
