using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// El único camino de una lectura del catálogo (ADR 0074, enmienda del 2026-12-05), igual para el Asistente, WhatsApp y el MCP:
/// valida exposición por canal, un pedido mal armado autoriza antes la empresa que nombra; valida el esquema; autoriza con
/// <see cref="ICapabilityCaller"/>; ejecuta en <see cref="ICapabilityReadOnlyScope"/> y vuelve a autorizar, porque un permiso o
/// una versión legal pueden cambiar mientras corre. Ningún canal reescribe permisos, módulos ni RLS.
/// </summary>
public sealed class CapabilityInvoker(ICapabilityCaller caller, ICapabilityReadOnlyScope readOnly, ICompanyReader? companies = null)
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
        InvokeReportAsync(dataset, query, new ReportRun(CapabilityLimits.ReportRows),
            (effectiveRun, ct) => readOnly.RunAsync<IReportExecutor, Result<ReportResult>>(
                (executor, inner) => executor.RunAsync(query, effectiveRun, inner), ct),
            cancellationToken);

    /// <summary>
    /// Autoriza el reporte (incluido el alcance por empresa cuando pide permisos de empresa), corre <paramref name="execute"/>
    /// y vuelve a autorizar antes de devolver el resultado.
    /// </summary>
    internal async Task<Result<ReportResult>> InvokeReportAsync(ReportDatasetDefinition dataset, ReportQuery query, ReportRun run,
        Func<ReportRun, CancellationToken, Task<Result<ReportResult>>> execute, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(execute);

        var capability = dataset.ToCapability(export: run.WholeOnly);
        if (await AuthorizeAsync(capability, null, cancellationToken) is { } denied) return denied;
        if (await AuthorizeReportCompaniesAsync(dataset, capability, query, cancellationToken) is { } companyDenied)
            return companyDenied;

        var permitted = await ResolvePermittedCompaniesAsync(capability, cancellationToken);
        if (permitted is { Count: 0 }) return CapabilityErrors.NotAvailable;

        Result<ReportResult> result;
        try
        {
            result = await execute(run with { PermittedCompanyIds = permitted }, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && readOnly.IsStatementTimeout(exception))
        {
            return ReportQueryErrors.Timeout;
        }
        if (result.IsFailure) return result;
        if (await AuthorizeAsync(capability, null, cancellationToken) is { } revoked) return revoked;
        if (await AuthorizeReportCompaniesAsync(dataset, capability, query, cancellationToken) is { } companyRevoked)
            return companyRevoked;
        var afterPermitted = await ResolvePermittedCompaniesAsync(capability, cancellationToken);
        if (!StillCovers(permitted, afterPermitted)) return CapabilityErrors.NotAvailable;
        return HasDisallowedSubjects(capability, result.Value) ? CapabilityErrors.NotAvailable : result;
    }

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
        if (companies is not null && arguments.ValueKind == JsonValueKind.Object && !arguments.TryGetProperty("companyId", out _)
            && capability.Access == Access.Business && capability.Parameters.Any(p => p is { Name: "companyId", Type: "uuid", Required: true })
            && CapabilityArguments.IsValid(arguments, [.. capability.Parameters.Where(p => p.Name != "companyId")]))
        {
            var choice = await ChooseCompanyAsync(companies, capability, cancellationToken);
            if (choice.IsFailure) return choice.Error;
            var completed = JsonObject.Create(arguments)!;
            completed.Add("companyId", choice.Value);
            arguments = JsonSerializer.SerializeToElement(completed);
        }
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
        catch (InvalidCursorException) when (!cancellationToken.IsCancellationRequested)
        {
            // El lector comprueba la posición. El rechazo indica el nombre del argumento de la herramienta.
            return FieldErrors.Validation("cursor", ValidationTexts.CursorInvalid);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && readOnly.IsStatementTimeout(exception))
        {
            // La transacción quedó abortada: no se vuelve a autorizar sobre ella. Pasa igual si la ejecución corrió en un alcance
            // propio (llega como CapabilityTimeoutException) o en el que abrió el canal (llega la excepción de la base).
            return ReportQueryErrors.Timeout;
        }
        if (result.IsFailure) return result;
        if (await AuthorizeAsync(capability, company, cancellationToken) is { } revoked) return revoked;
        return HasDisallowedSubjects(capability, result.Value) ? CapabilityErrors.NotAvailable : result;
    }

    private async Task<Result<Guid>> ChooseCompanyAsync(ICompanyReader reader, ReadCapability capability, CancellationToken ct)
    {
        if (!await IsAllowedAsync(capability, null, ct)) return CapabilityErrors.NotAvailable;
        var permitted = await ResolvePermittedCompaniesAsync(capability, ct);
        if (permitted is { Count: 0 }) return CapabilityErrors.NotAvailable;
        var rows = await reader.ListActiveChoicesAsync(permitted, CapabilityLimits.SmallPageRows, ct);
        if (rows.Count == 0 || !await IsAllowedAsync(capability, null, ct)) return CapabilityErrors.NotAvailable;
        var latest = await ResolvePermittedCompaniesAsync(capability, ct);
        if (rows.Any(row => permitted is not null && !permitted.Contains(row.Id) || latest is not null && !latest.Contains(row.Id)))
            return CapabilityErrors.NotAvailable;
        return rows.Count == 1 ? rows[0].Id
            : CapabilityErrors.CompanyRequired([.. rows.Select(row => new CapabilityCompanyChoice(row.Id, row.Name))]);
    }

    private async Task<Error?> AuthorizeAsync(ReadCapability capability, Guid? companyId, CancellationToken ct)
    {
        if (!await IsAllowedAsync(capability, null, ct)) return CapabilityErrors.NotAvailable;
        if (companyId is { } company && !await IsAllowedAsync(capability, company, ct)) return CompanyErrors.NotFound;
        return null;
    }

    private async Task<Error?> AuthorizeReportCompaniesAsync(ReportDatasetDefinition dataset, ReadCapability capability,
        ReportQuery query, CancellationToken ct)
    {
        if (dataset.CompanyDimension is not { } companyDimension) return null;
        foreach (var filter in query.Filters)
        {
            if (!string.Equals(filter.Dimension, companyDimension, StringComparison.Ordinal)
                || filter.Op is not (ReportFilterOperator.Eq or ReportFilterOperator.In))
                continue;
            IReadOnlyList<string>? rawValues = filter.Op == ReportFilterOperator.In
                ? filter.Values
                : filter.Value is null ? null : [filter.Value];
            if (rawValues is null) continue;
            foreach (var raw in rawValues)
            {
                if (Guid.TryParse(raw, CultureInfo.InvariantCulture, out var companyId)
                    && !await IsAllowedAsync(capability, companyId, ct))
                    return CompanyErrors.NotFound;
            }
        }
        return null;
    }

    private async Task<IReadOnlySet<Guid>?> ResolvePermittedCompaniesAsync(ReadCapability capability, CancellationToken ct)
    {
        var requiredCompany = capability.Permissions.Where(Permissions.CompanyScoped.Contains).ToArray();
        var anyOfCompany = capability.AnyOfPermissions?.Where(Permissions.CompanyScoped.Contains).ToArray() ?? [];
        if (requiredCompany.Length == 0 && anyOfCompany.Length == 0) return null;

        IReadOnlySet<Guid>? permitted = null;
        if (requiredCompany.Length > 0)
            permitted = await caller.PermittedCompanyIdsAsync(capability.Access, requiredCompany, capability.Module, ct);

        if (anyOfCompany.Length > 0)
        {
            var anyOfOrg = capability.AnyOfPermissions!.Where(permission => !Permissions.CompanyScoped.Contains(permission)).ToArray();
            var satisfiedByOrg = false;
            foreach (var permission in anyOfOrg)
            {
                if (await caller.CanInvokeAsync(capability.Access, [permission], capability.Module, null, ct))
                {
                    satisfiedByOrg = true;
                    break;
                }
            }

            if (!satisfiedByOrg)
            {
                IReadOnlySet<Guid>? union = new HashSet<Guid>();
                foreach (var permission in anyOfCompany)
                {
                    var companies = await caller.PermittedCompanyIdsAsync(capability.Access, [permission], capability.Module, ct);
                    if (companies is null) { union = null; break; }
                    ((HashSet<Guid>)union).UnionWith(companies);
                }

                if (union is not null)
                    permitted = permitted is null ? union : new HashSet<Guid>(permitted.Intersect(union));
            }
        }

        return permitted;
    }

    private static bool StillCovers(IReadOnlySet<Guid>? before, IReadOnlySet<Guid>? after) =>
        after is null || (before is not null && before.IsSubsetOf(after));

    private bool HasDisallowedSubjects<TData>(ReadCapability capability, TData value) =>
        capability.Exposure.Kind == CapabilityExposureKind.PlatformWithoutPeople
        && caller.Channel != CapabilityChannel.Assistant
        && value switch
        {
            CapabilityData data => data.AssistantProjection is { } projection
                && (projection.SubjectUserIds.Count > 0 || projection.Subjects.Count > 0),
            ReportResult report => report.SubjectUserIds.Count > 0,
            _ => false,
        };

    /// <summary>Una consulta sin versión elige por canal antes de autorizar. Una denegación nunca recupera una versión anterior.</summary>
    internal IReadOnlyList<T> LatestForChannel<T>(IEnumerable<T> entries, Func<T, ReadCapability> describe) =>
        LatestForChannel(entries, describe, caller.Channel, caller.Access);

    internal static IReadOnlyList<T> LatestForChannel<T>(IEnumerable<T> entries, Func<T, ReadCapability> describe,
        CapabilityChannel channel, Access? access)
    {
        var selected = new List<T>();
        foreach (var group in entries.GroupBy(entry => describe(entry).Key, StringComparer.Ordinal))
        {
            var versions = group.ToDictionary(entry => describe(entry).Version);
            // Las capacidades únicas conservan el catálogo completo para la revalidación de conversaciones anteriores.
            if (versions.Count == 1) selected.Add(group.First());
            else
            {
                foreach (var candidate in versions.OrderByDescending(pair => pair.Key))
                {
                    var read = describe(candidate.Value);
                    if (!read.Exposure.Allows(channel, read.Access ?? access)) continue;
                    selected.Add(candidate.Value);
                    break;
                }
            }
        }
        return selected;
    }

    private bool Matches(ReadCapability capability) =>
        capability.Requires?.Invoke() != false
        && (capability.Access is null || capability.Access == caller.Access)
        && capability.Exposure.Allows(caller.Channel, capability.Access ?? caller.Access);

    private async Task<bool> IsAllowedAsync(ReadCapability capability, Guid? companyId, CancellationToken ct)
    {
        if (!Matches(capability)
            || !await caller.CanInvokeAsync(capability.Access, capability.PermissionsFor(caller.Access), capability.Module, companyId, ct))
            return false;
        foreach (var module in capability.AlsoRequires)
            if (!await caller.CanInvokeAsync(capability.Access, [], module, companyId, ct)) return false;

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
