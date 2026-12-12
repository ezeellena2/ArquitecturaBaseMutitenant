using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

/// <summary>Prepara el efecto fuera de la UoW. Consultar un resultado incierto nunca vuelve a solicitar su efecto.</summary>
public interface IFormActionEffect
{
    FormRuleActionKind Kind { get; }
    Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct);
    Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct);
}

public interface IFormPreparedAction
{
    /// <summary>Confirma los datos preparados o escribe una salida durable dentro de la UoW del consumidor.</summary>
    Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct);

    /// <summary>Confirma o libera los recursos preparados después del límite. Un commit en duda conserva su candidato.</summary>
    Task FinishAsync(FormActionCommitStatus status) => Task.CompletedTask;
}
