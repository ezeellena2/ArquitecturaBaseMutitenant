using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormTemplateRepository
{
    Task<FormTemplate?> FindAsync(Guid templateId, CancellationToken ct);
    Task<FormTemplate?> GetForUpdateAsync(Guid templateId, CancellationToken ct);
    Task<FormTemplate?> GetPublishedForShareAsync(Guid templateId, CancellationToken ct);
    Task<FormTemplateVersion?> FindVersionAsync(Guid versionId, CancellationToken ct);
    Task<FormTemplateCategory?> FindCategoryAsync(Guid categoryId, CancellationToken ct);
    Task LockCategoriesAsync(CancellationToken ct);
    Task<FormTemplateCategory?> FindAdjacentCategoryAsync(int position, FormCatalogMoveDirection direction, CancellationToken ct);
    Task<int> FindLastCategoryPositionAsync(CancellationToken ct);
    Task<bool> CategoryHasTemplatesAsync(Guid categoryId, CancellationToken ct);
    void Add(FormTemplate template);
    void Add(FormTemplateCategory category);
    void Add(FormTemplateVersion version);
    void MarkUpdated(FormTemplate template);
    void MarkUpdated(FormTemplateCategory category);
    void Remove(FormTemplateCategory category);
}
