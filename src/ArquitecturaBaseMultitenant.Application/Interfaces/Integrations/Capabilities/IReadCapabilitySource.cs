using System.Resources;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// Las lecturas de un área, declaradas una vez para todos los canales (ADR 0074, enmienda del 2026-12-05). Hay una por área,
/// de sufijo <c>ReadSource</c>, y ejecuta cada lectura con el mismo <c>I&lt;X&gt;Service</c> que su controller. No autoriza:
/// lo hace <c>CapabilityInvoker</c> con <see cref="ICapabilityCaller"/>, antes y después de ejecutar, dentro de
/// <see cref="ICapabilityReadOnlyScope"/>.
/// </summary>
public interface IReadCapabilitySource
{
    /// <summary>Las lecturas del área, estáticas: no dependen de quién llama ni de la organización.</summary>
    IReadOnlyList<ReadCapability> Capabilities { get; }

    /// <summary>Los textos del área (<c>Read.&lt;clave&gt;@&lt;versión&gt;.Description</c>, <c>.Subject</c>, <c>.Example</c> y <c>.Param.*</c>).</summary>
    ResourceManager Texts { get; }

    /// <summary>Ejecuta una lectura de <see cref="Capabilities"/> con argumentos que ya cumplen su esquema.</summary>
    Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken);
}
