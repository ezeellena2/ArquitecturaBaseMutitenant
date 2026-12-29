using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Contracts.Common;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que los contratos con datos sensibles oculten sus valores en ToString. Evita que el registro
/// de una solicitud revele correos, códigos o tickets.
/// </summary>
public sealed partial class SensitiveToStringLoggingTests
{
    private const string Sentinel = "private-value-7fbd63";
    private static readonly Assembly ApiAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Api");

    [Fact]
    public void Sensitive_http_requests_hide_values_from_ToString()
    {
        var violations = SensitiveRequests(ApiAssembly)
            .Where(type => !HasSafeToString(CreateWithSentinel(type), Sentinel))
            .Select(type => type.Name)
            .ToArray();

        Assert.True(violations.Length == 0, string.Join(", ", violations));
    }

    [Fact]
    public void Detector_distinguishes_record_default_ToString_from_redacted_override()
    {
        Assert.False(HasSafeToString(new UnsafePhoneHttpRequest(Sentinel), Sentinel));
        Assert.True(HasSafeToString(new PhoneInputHttpRequest("AR", Sentinel), Sentinel));
    }

    /// <summary>
    /// Los filtros privados de las respuestas (E15, B11) viajan en el cuerpo y nunca salen en un log: ni la búsqueda, ni los valores de
    /// una condición, ni las empresas o las claves de las columnas, en ningún pedido de la planilla, los conteos, el detalle, el Excel
    /// o el tablero, del contrato HTTP ni de la capa de aplicación.
    /// </summary>
    [Fact]
    public void Private_record_filters_hide_their_values_from_ToString()
    {
        var conditionHttp = new FormRecordConditionHttpInput(Guid.NewGuid(), FormConditionOperators.Contains, [Sentinel]);
        var filtersHttp = new FormRecordFiltersHttpRequest(Sentinel, [Sentinel],
            [new FormRecordRespondentFilterHttpInput(FormRespondentKind.Member, Guid.NewGuid())], [1],
            new FormRecordReceivedFilterHttpInput(FormRecordReceivedPreset.Today, null, null), [conditionHttp]);
        var condition = new FormRecordConditionInput(Guid.NewGuid(), FormConditionOperators.Contains, [Sentinel]);
        var filters = new FormRecordFiltersInput(Sentinel, [Sentinel], [new FormRecordRespondentInput(FormRespondentKind.Member, Guid.NewGuid())],
            [1], new FormRecordReceivedInput(FormRecordReceivedPreset.Today, null, null), [condition]);
        object[] requests =
        [
            conditionHttp,
            filtersHttp,
            new SearchFormRecordsHttpRequest(filtersHttp, 1, 10, Sentinel, null, null),
            new FormRecordFacetsHttpRequest(filtersHttp, [Sentinel]),
            new FormRecordFacetOptionsHttpRequest(filtersHttp, Sentinel, Sentinel, 1, 10),
            new FormRecordNavigationHttpRequest(filtersHttp, Sentinel, null, null),
            new ExportFormRecordsHttpRequest(filtersHttp, Sentinel, null, null, FormRecordExportColumns.Visible, [Sentinel]),
            new FormDashboardHttpRequest(filtersHttp, FormDashboardPeriod.Day),
            condition,
            filters,
            new SearchFormRecordsRequest { Search = Sentinel, Sort = Sentinel, Filters = filters },
            new FormRecordFacetsRequest(filters, [Sentinel]),
            new FormRecordFacetOptionsRequest { Search = Sentinel, Dimension = Sentinel, Filters = filters },
            new ExportFormRecordsRequest(filters, Sentinel, null, null, FormRecordExportColumns.Visible, [Sentinel]),
            new FormDashboardRequest(filters, FormDashboardPeriod.Day),
        ];

        Assert.All(requests, request => Assert.True(HasSafeToString(request, Sentinel), request.GetType().Name));
    }

    // Los pedidos y las partes que llevan adentro (*HttpInput), del núcleo y de los módulos (api-http.md). Un sí o no, un id o un
    // número (OfferAccountLink) no llevan el dato: cuentan los textos y las partes.
    private static IEnumerable<Type> SensitiveRequests(Assembly assembly) =>
        assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false }
            && (type.Name.EndsWith("HttpRequest", StringComparison.Ordinal) || type.Name.EndsWith("HttpInput", StringComparison.Ordinal))
            && type.Namespace is { } ns
            && (ns.StartsWith("ArquitecturaBaseMultitenant.Api.Contracts", StringComparison.Ordinal)
                || (ns.StartsWith("ArquitecturaBaseMultitenant.Api.Modules.", StringComparison.Ordinal)
                    && ns.Contains(".Contracts", StringComparison.Ordinal)))
            && type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Any(property => !property.PropertyType.IsValueType
                    && SensitiveNames.Any(name => property.Name.Contains(name, StringComparison.OrdinalIgnoreCase))));

    private static readonly string[] SensitiveNames =
        ["Email", "Phone", "Number", "Tax", "Token", "Password", "Secret", "Code", "Link", "Document"];

    private static object CreateWithSentinel(Type type)
    {
        var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .FirstOrDefault() ?? throw new InvalidOperationException($"No public constructor for {type.FullName}.");
        var arguments = constructor.GetParameters()
            .Select(parameter => parameter.ParameterType == typeof(string)
                ? (object?)Sentinel
                : parameter.ParameterType.IsValueType
                    ? Activator.CreateInstance(parameter.ParameterType)
                    : null)
            .ToArray();
        return constructor.Invoke(arguments);
    }

    private static bool HasSafeToString(object value, string sentinel) =>
        value.ToString() is { } rendered && !rendered.Contains(sentinel, StringComparison.Ordinal);

    private sealed record UnsafePhoneHttpRequest(string? Number);
}
