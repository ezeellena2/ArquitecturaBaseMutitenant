using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Las plantillas publicadas que un turno de autoría puede ofrecer y luego comprobar.</summary>
internal sealed class FormDocumentAuthoringLibraryResolver(IFormTemplateLibraryService templates)
{
    internal async Task<IReadOnlyList<StructuredDocumentTemplate>> ListAsync(CancellationToken ct)
    {
        var rows = await templates.ListAsync(new FormLibraryListRequest { Page = 1, PageSize = 20 }, ct);
        return rows.IsSuccess ? [.. rows.Value.Items.Select(template => new StructuredDocumentTemplate(template.Id, template.Name, template.Description))] : [];
    }

    internal async Task<FormDocumentSimilarTemplateResponse?> FindAsync(IReadOnlyList<Guid> choices, Guid? id,
        CancellationToken ct)
    {
        if (id is not { } selected || !choices.Contains(selected)) return null;
        var current = await templates.GetAsync(selected, ct);
        return current.IsSuccess ? new(current.Value.Id, current.Value.Name, current.Value.VersionNumber) : null;
    }
}
