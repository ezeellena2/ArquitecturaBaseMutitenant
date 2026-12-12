namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRuleRevisionRow(int Revision, DateTime SavedAtUtc, Guid SavedByUserId);
