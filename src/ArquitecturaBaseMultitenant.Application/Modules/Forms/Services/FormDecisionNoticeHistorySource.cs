using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>«Se aprobó» y «Se rechazó tu solicitud», para quien la cargó y mientras pueda ver sus respuestas de ese formulario.</summary>
internal sealed class FormDecisionNoticeHistorySource(IFormOwnSubmissionReader submissions, IPermissionService permissions)
    : INoticeHistorySource
{
    internal const string Approved = "formApproved";
    internal const string Rejected = "formRejected";

    public IReadOnlyList<string> Kinds { get; } = [Approved, Rejected];
    public string Module => "forms";
    public string Area => "formDecisions";
    public ResourceManager Texts => FormsTexts.ResourceManager;

    public Task<bool> HasAccessAsync(Guid userId, CancellationToken ct) =>
        permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct);

    public Task<IReadOnlyCollection<Guid>> ListVisibleOriginsAsync(Guid userId, IReadOnlyCollection<Guid> originIds, CancellationToken ct) =>
        submissions.ListVisibleFormsAsync(originIds, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> ListLinksAsync(Guid userId, IReadOnlyCollection<NoticeEntryRow> entries,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var present = await submissions.ListPresentAsync(userId, [.. entries.Select(entry => entry.SubjectId).Distinct()], ct);
        return entries.Where(entry => present.Contains(entry.SubjectId)).ToDictionary(entry => entry.Id,
            entry => ReturnUrls.OwnRecord(entry.OriginId, entry.SubjectId));
    }
}
