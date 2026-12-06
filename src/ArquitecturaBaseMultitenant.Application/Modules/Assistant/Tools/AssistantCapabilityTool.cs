using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Una <see cref="ReadCapability"/> de una <see cref="IReadCapabilitySource"/> como herramienta del turno (ADR 0074). La
/// autoriza y ejecuta <see cref="CapabilityInvoker"/> en el alcance de solo lectura que el turno ya abrió para la herramienta.
/// </summary>
internal sealed class AssistantCapabilityTool(ReadCapability capability, IReadCapabilitySource source, CapabilityInvoker invoker) : IAssistantTool
{
    public string Key => capability.Key;
    public Access? Access => capability.Access;
    public IReadOnlyList<string> Permissions => capability.Permissions;
    public string DescriptionKey => "Tool." + capability.Key;
    public JsonElement Schema => CapabilitySchema.Of(capability.Parameters);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => invoker.IsAvailableAsync(capability, cancellationToken);

    public async Task<Result<AssistantToolData>> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken) =>
        Translate(await invoker.InvokeAsync<AssistantToolData>(capability, arguments, async (parsed, ct) =>
        {
            var data = await source.ExecuteAsync(capability, parsed, ct);
            if (data.IsFailure) return data.Error;
            // El turno solo sabe copiar las proyecciones cerradas del Asistente: otra falla cerrada.
            return data.Value is AssistantToolData tool ? tool : CapabilityErrors.NotAvailable;
        }, cancellationToken));

    /// <summary>El rechazo del núcleo es, para el turno, el de siempre del Asistente.</summary>
    internal static Result<AssistantToolData> Translate(Result<AssistantToolData> result) =>
        result.IsFailure && result.Error.Code == CapabilityErrors.NotAvailableCode ? AssistantErrors.QuickQueryNotAvailable : result;
}
