using System.Collections.ObjectModel;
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
/// autoriza y ejecuta <see cref="CapabilityInvoker"/> en el alcance de solo lectura que el turno ya abrió para la herramienta.
/// El turno consume únicamente la <see cref="CapabilityAssistantProjection"/> que devuelve cada fuente (o un
/// <see cref="AssistantToolData"/> propio del Asistente, como ayuda) y falla cerrado si falta; <see cref="ExecuteForQuickAsync"/>
/// conserva el armado exclusivo de los accesos rápidos del Inicio en <see cref="AssistantToolDataBuilder"/>.
/// </summary>
internal sealed class AssistantCapabilityTool(ReadCapability capability, IReadCapabilitySource source, CapabilityInvoker invoker)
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

    public async Task<Result<AssistantToolData>> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var result = Translate(await invoker.InvokeAsync<AssistantToolData>(capability, arguments, async (parsed, ct) =>
        {
            var data = await source.ExecuteAsync(capability, parsed, ct);
            if (data.IsFailure) return data.Error;
            if (data.Value is AssistantToolData tool) return tool;
            return data.Value.AssistantProjection is { } projection
                ? AssistantToolDataBuilder.Project(projection)
                : AssistantErrors.QuickQueryNotAvailable;
        }, cancellationToken));
        if (result.IsFailure) return result;
        // La empresa que autorizó el invocador viaja con los datos: sin ella, después solo se podría mirar el permiso «en alguna».
        IReadOnlySet<Guid> companies = CapabilityArguments.NamedId(arguments, "companyId") is { } company
            ? new HashSet<Guid> { company } : ReadOnlySet<Guid>.Empty;
        return result.Value with { Requirement = AssistantReadRequirement.Of(capability, companies) };
    }

    /// <summary>Ejecución dedicada a los accesos rápidos del Inicio (<see cref="Services.AssistantQuickService"/>).</summary>
    public async Task<Result<AssistantToolData>> ExecuteForQuickAsync(JsonElement arguments, CancellationToken cancellationToken) =>
        Translate(await invoker.InvokeAsync<AssistantToolData>(capability, arguments, async (parsed, ct) =>
        {
            var data = await source.ExecuteAsync(capability, parsed, ct);
            return data.IsFailure ? data.Error : AssistantToolDataBuilder.BuildQuick(capability.Key, data.Value);
        }, cancellationToken));

    /// <summary>El rechazo del núcleo es, para el turno, el de siempre del Asistente.</summary>
    internal static Result<AssistantToolData> Translate(Result<AssistantToolData> result) =>
        result.IsFailure && result.Error.Code == CapabilityErrors.NotAvailableCode ? AssistantErrors.QuickQueryNotAvailable : result;
}
