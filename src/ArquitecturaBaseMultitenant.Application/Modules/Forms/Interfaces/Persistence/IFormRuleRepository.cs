using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Revisiones inmutables de las reglas de la organización activa. El servicio escribe después de bloquear el estado del formulario.</summary>
public interface IFormRuleRepository
{
    Task<FormRuleSet?> FindByIdAsync(Guid ruleSetId, CancellationToken ct);
    Task<FormRuleSet?> FindCurrentAsync(Guid definitionId, CancellationToken ct);
    Task<FormRuleSet?> FindRevisionAsync(Guid definitionId, int revision, CancellationToken ct);
    Task<PagedResult<FormRuleRevisionRow>> ListRevisionsAsync(Guid definitionId, PagedRequest request, CancellationToken ct);
    void Add(FormRuleSet ruleSet);
}
