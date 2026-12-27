using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Una <see cref="ReadCapability"/> de una <see cref="IReadCapabilitySource"/> como herramienta del turno (ADR 0074). La
/// autoriza y ejecuta <see cref="CapabilityInvoker"/> en el alcance de solo lectura que el turno ya abrió para la herramienta, y
/// <see cref="AssistantToolDataBuilder"/> arma con lo leído lo que ve el modelo. Es la única herramienta de lectura del turno.
/// </summary>
internal sealed class AssistantCapabilityTool(ReadCapability capability, IReadCapabilitySource source, CapabilityInvoker invoker,
    AssistantToolDataBuilder builder)
{
    internal ReadCapability Capability => capability;
    public string Key => capability.Key;
    public Access? Access => capability.Access;
    public IReadOnlyList<string> Permissions => capability.Permissions;
    public string LabelKey => "Tool." + capability.Key;
    public string Description(CultureInfo culture) => CapabilityTexts.ReadDescription(source, capability, culture);
    public string Subject(CultureInfo culture) => CapabilityTexts.ReadSubject(source, capability, culture);
    public JsonElement Schema(CultureInfo culture) => CapabilitySchema.ForRead(capability, source.Texts, culture);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => invoker.IsAvailableAsync(capability, cancellationToken);

    public async Task<Result<AssistantToolData>> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken) =>
        Translate(await invoker.InvokeAsync<AssistantToolData>(capability, arguments, async (parsed, ct) =>
        {
            var data = await source.ExecuteAsync(capability, parsed, ct);
            return data.IsFailure ? data.Error : await builder.BuildAsync(capability.Key, data.Value, ct);
        }, cancellationToken));

    /// <summary>El rechazo del núcleo es, para el turno, el de siempre del Asistente.</summary>
    internal static Result<AssistantToolData> Translate(Result<AssistantToolData> result) =>
        result.IsFailure && result.Error.Code == CapabilityErrors.NotAvailableCode ? AssistantErrors.QuickQueryNotAvailable : result;
}
