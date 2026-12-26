namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record UseFormTemplateRequest(Guid TemplateId, string? Name, string? Prefix, Guid? FolderId = null);
