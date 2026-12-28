using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Consulta disponibilidad y ejecuta herramientas del catálogo para los accesos rápidos del Inicio en alcance READ ONLY.</summary>
internal sealed class AssistantToolResolver(AssistantToolCatalog catalog, ICapabilityReadOnlyScope readOnly)
{
    internal Task<bool> IsAvailableAsync(string key, CancellationToken ct) =>
        catalog.Find(key)?.IsAvailableAsync(ct) ?? Task.FromResult(false);
    /// <summary>ADR 0068 §5: la herramienta corre en el alcance READ ONLY y descartado, con la organización y la persona de quien pide.</summary>
    internal Task<Result<AssistantToolData>> ExecuteAsync(string key, JsonElement arguments, CancellationToken ct) =>
        readOnly.RunAsync<AssistantToolCatalog, Result<AssistantToolData>>((inner, c) =>
            inner.Find(key)?.ExecuteForQuickAsync(arguments, c) ?? Task.FromResult(Result.Failure<AssistantToolData>(AssistantErrors.QuickQueryNotAvailable)), ct);
}
