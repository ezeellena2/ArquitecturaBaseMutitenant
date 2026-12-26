namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormEntryListHttpQuery(int? Page, int? PageSize, string? Search, string? Status, string? Sort,
    Guid? FolderId = null, bool? WithoutFolder = null);

public sealed record FormEntryOptionsHttpQuery(int? Page, int? PageSize, string? Search, Guid? DependsOn);

public sealed record FormEntrySubmitHttpRequest(Guid VersionId, string? Answers);
