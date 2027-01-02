using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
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
    // El modelo recibe la indicación breve del área. El contrato público de MCP conserva la descripción completa.
    public string Description(CultureInfo culture) =>
        source.Texts.GetString($"Read.{Key}@{capability.Version}.Prompt", culture)
        ?? CapabilityTexts.ReadDescription(source, capability, culture);
    public string Subject(CultureInfo culture) => CapabilityTexts.ReadSubject(source, capability, culture);
    internal string? Keywords(CultureInfo culture) =>
        source.Texts.GetString($"Read.{Key}@{capability.Version}.Keywords", culture);
    internal string Example(CultureInfo culture) => CapabilityTexts.ReadExample(source, capability, culture);
    public JsonElement Schema(CultureInfo culture) => CapabilitySchema.ForRead(capability, source.Texts, culture, compact: true);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => invoker.IsAvailableAsync(capability, cancellationToken);

    public async Task<Result<AssistantToolData>> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken,
        AssistantToolOffer? offer = null) =>
        Translate(await invoker.InvokeAsync<AssistantToolData>(capability, arguments, async (parsed, ct) =>
        {
            var data = source is IAssistantTurnReadSource restricted && offer is not null
                ? await restricted.ExecuteInTurnAsync(capability, parsed, offer, ct)
                : await source.ExecuteAsync(capability, parsed, ct);
            if (data.IsFailure) return data.Error;
            var projection = data.Value.AssistantProjection;
            var tool = data.Value as AssistantToolData ?? (projection is null ? null : AssistantToolDataBuilder.Project(projection));
            if (tool is null) return AssistantErrors.QuickQueryNotAvailable;
            // Se conserva la empresa autorizada y, en «Para resolver», el alcance de cada fila que llegó al modelo.
            IReadOnlySet<Guid> companies = parsed.Id("companyId") is { } company
                ? new HashSet<Guid> { company } : ReadOnlySet<Guid>.Empty;
            var requirement = AssistantReadRequirement.Of(capability, companies, projection);
            return tool with
            {
                Requirement = requirement is null ? null : requirement with { Proof = AssistantReadProof.Of(capability, parsed.Json, projection) },
            };
        }, cancellationToken));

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
