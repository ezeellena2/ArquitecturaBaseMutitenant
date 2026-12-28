using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Declara las funciones del núcleo o de un módulo instalado para el panel de trabajos.</summary>
public interface IWorkFunctionContributor
{
    IEnumerable<WorkFunction> Functions { get; }
}
