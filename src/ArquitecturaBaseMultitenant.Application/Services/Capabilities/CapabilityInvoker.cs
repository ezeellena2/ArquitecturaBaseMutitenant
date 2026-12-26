using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// El único camino de una lectura del catálogo (ADR 0074, enmienda del 2026-12-05), igual para el Asistente y el MCP:
/// un pedido mal armado autoriza antes la empresa que nombra; valida el esquema; autoriza con <see cref="ICapabilityCaller"/>;
/// ejecuta en <see cref="ICapabilityReadOnlyScope"/> y vuelve a autorizar, porque un permiso o una versión legal pueden cambiar
/// mientras corre. Ningún canal reescribe permisos, módulos ni RLS.
/// </summary>
public sealed class CapabilityInvoker(ICapabilityCaller caller, ICapabilityReadOnlyScope readOnly)
{
    /// <summary>Si quien llama puede usar la capacidad ahora. Filtra lo que se ofrece; nunca reemplaza la autorización al ejecutar.</summary>
    public Task<bool> IsAvailableAsync(ReadCapability capability, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        return IsAllowedAsync(capability, null, cancellationToken);
    }

    // Sólo para descubrir el catálogo. La ejecución siempre vuelve a pasar por AuthorizeAsync.
    internal async Task<IReadOnlyList<T>> ListAvailableAsync<T>(IEnumerable<T> entries, Func<T, ReadCapability> describe,
        CancellationToken ct)
    {
        if (caller is not IBusinessCapabilityCaller { Access: Access.Business } business)
        {
            var available = new List<T>();
            foreach (var entry in entries)
                if (await IsAvailableAsync(describe(entry), ct)) available.Add(entry);
            return available;
        }

        var candidates = entries.Select(entry => (Entry: entry, Capability: describe(entry)))
            .Where(item => Matches(item.Capability)).ToArray();
        if (candidates.Length == 0) return [];
        var allowed = await business.FilterBusinessAsync(candidates.Select(item => item.Capability).ToArray(), ct);
        return candidates.Where(item => allowed.Contains(item.Capability)).Select(item => item.Entry).ToArray();
    }

    /// <summary>
    /// Ejecuta la capacidad con su <see cref="IReadCapabilitySource"/> en un alcance de solo lectura nuevo. Un error de
    /// validación o de algo que no existe es del pedido (KAN-101): el canal decide si vuelve como rechazo; perder el acceso, el
    /// permiso o el módulo da <see cref="CapabilityErrors.NotAvailable"/>, y una empresa fuera del alcance,
    /// <see cref="CompanyErrors.NotFound"/>. Pasar el <c>statement_timeout</c> da <see cref="ReportQueryErrors.Timeout"/>.
    /// </summary>
    public Task<Result<CapabilityData>> InvokeAsync(ReadCapability capability, JsonElement arguments, CancellationToken cancellationToken) =>
        InvokeAsync(capability, arguments, (parsed, ct) => readOnly.RunAsync<IEnumerable<IReadCapabilitySource>, Result<CapabilityData>>(
            (sources, inner) => SourceOf(sources, capability).ExecuteAsync(capability, parsed, inner), ct), cancellationToken);

    /// <summary>Autoriza el reporte y ejecuta su motor en un alcance de solo lectura propio.</summary>
    public Task<Result<ReportResult>> InvokeReportAsync(ReportDatasetDefinition dataset, ReportQuery query, CancellationToken cancellationToken) =>
        InvokeAsync(dataset.ToCapability(), EmptyArguments, (_, ct) => readOnly.RunAsync<IReportExecutor, Result<ReportResult>>(
            (executor, inner) => executor.RunAsync(query, new ReportRun(CapabilityLimits.ReportRows), inner), ct), cancellationToken);

    private static readonly JsonElement EmptyArguments = JsonSerializer.SerializeToElement(new { });

    /// <summary>
    /// El mismo camino con una ejecución dada, para un canal que ya corre dentro de <see cref="ICapabilityReadOnlyScope"/> (el
    /// turno del Asistente abre uno por herramienta) y no debe abrir otro.
    /// </summary>
    internal async Task<Result<TData>> InvokeAsync<TData>(ReadCapability capability, JsonElement arguments,
        Func<CapabilityArguments, CancellationToken, Task<Result<TData>>> execute, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(execute);
        // KAN-101: un pedido mal armado que nombra una empresa la autoriza antes, así un permiso de empresa quitado corta como
        // Company.NotFound y no vuelve al modelo como un error de esquema que puede corregir.
        if (!CapabilityArguments.IsValid(arguments, capability.Parameters))
            return await AuthorizeAsync(capability, capability.Parameters.Any(p => p.Name == "companyId")
                ? CapabilityArguments.NamedId(arguments, "companyId") : null, cancellationToken) ?? CapabilityErrors.NotAvailable;
        var parsed = new CapabilityArguments(arguments);
        var company = parsed.Id("companyId");
        if (await AuthorizeAsync(capability, company, cancellationToken) is { } denied) return denied;
        Result<TData> result;
        try
        {
            result = await execute(parsed, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && readOnly.IsStatementTimeout(exception))
        {
            // La transacción quedó abortada: no se vuelve a autorizar sobre ella. Pasa igual si la ejecución corrió en un alcance
            // propio (llega como CapabilityTimeoutException) o en el que abrió el canal (llega la excepción de la base).
            return ReportQueryErrors.Timeout;
        }
        if (result.IsFailure) return result;
        return await AuthorizeAsync(capability, company, cancellationToken) is { } revoked ? revoked : result;
    }

    private async Task<Error?> AuthorizeAsync(ReadCapability capability, Guid? companyId, CancellationToken ct)
    {
        if (!await IsAllowedAsync(capability, null, ct)) return CapabilityErrors.NotAvailable;
        if (companyId is { } company && !await IsAllowedAsync(capability, company, ct)) return CompanyErrors.NotFound;
        return null;
    }

    private bool Matches(ReadCapability capability) =>
        capability.Requires?.Invoke() != false && (capability.Access is null || capability.Access == caller.Access);

    private async Task<bool> IsAllowedAsync(ReadCapability capability, Guid? companyId, CancellationToken ct)
    {
        if (!Matches(capability)
            || !await caller.CanInvokeAsync(capability.Access, capability.Permissions, capability.Module, companyId, ct))
            return false;

        if (capability.AnyOfPermissions is not { Count: > 0 } anyOf) return true;
        foreach (var permission in anyOf)
            if (await caller.CanInvokeAsync(capability.Access, [permission], capability.Module, companyId, ct))
                return true;
        return false;
    }

    private static IReadCapabilitySource SourceOf(IEnumerable<IReadCapabilitySource> sources, ReadCapability capability) =>
        sources.SingleOrDefault(source => source.Capabilities.Any(item => item.Key == capability.Key && item.Version == capability.Version))
            ?? throw new InvalidOperationException($"No registered source declares the capability {capability.Key}@{capability.Version}.");
}
