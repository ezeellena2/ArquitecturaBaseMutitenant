using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que cada <c>ToModel</c> de la Api copie todas las propiedades del modelo de Application. Un mapeo armado
/// con <c>new() { A = A, B = B }</c> compila aunque el modelo sume una propiedad y nadie la copie: el dato llega vacío
/// al servicio sin que nada avise. Este test arma cada contrato dos veces, con valores distintos, y exige que cada
/// propiedad asignable del modelo cambie entre las dos: la que no cambia no sale de la entrada.
/// </summary>
public sealed class ContractMappingTests
{
    private const string MappingMethodName = "ToModel";

    private static readonly Assembly ApiAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Api");

    // Propiedades del modelo que el mapeo deja fijas a propósito, cada una con su motivo. La clave es
    // «origen→Modelo.Propiedad»: el origen es el contrato del ToModel o, si es un método suelto, su clase.
    private static readonly Dictionary<string, string> IntentionallyFixed = new(StringComparer.Ordinal)
    {
        ["OrganizationWhatsAppPhoneImportsController→WhatsAppPhoneImportRequest.ConsentConfirmed"] =
            "la vista previa no la pide; la importación la suma con un with en el controller",
        ["PlatformAuditQuery→ListPlatformAuditRequest.FromUtc"] = "la pantalla filtra por Period; solo el asistente pasa instantes",
        ["PlatformAuditQuery→ListPlatformAuditRequest.ToUtc"] = "la pantalla filtra por Period; solo el asistente pasa instantes",
        ["OrganizationAuditHttpQuery→ListOrganizationAuditRequest.FromUtc"] = "la pantalla filtra por Period; solo el asistente pasa instantes",
        ["OrganizationAuditHttpQuery→ListOrganizationAuditRequest.ToUtc"] = "la pantalla filtra por Period; solo el asistente pasa instantes",
        ["PlatformTenantsQuery→ListPlatformTenantsRequest.OnlyWithCreationDate"] = "filtro interno de la campana; no se expone por HTTP",
        ["PlatformTenantRetryHttpRequest→PlatformTenantStateRequest.Reason"] = "reintentar el alta no lleva motivo",
        ["CompanyMemberListHttpQuery→ListCompanyMembersRequest.OnlyCompanyInvitations"] = "alcance interno; no se expone por HTTP",
        ["OrganizationDomainListHttpQuery→ListOrganizationDomainsRequest.PendingPreview"] = "vista previa interna de Inicio; no se expone por HTTP",
        ["OrganizationUserListHttpQuery→ListOrganizationUsersRequest.RoleId"] = "filtro interno por rol; no se expone por HTTP",
        ["OrganizationUserListHttpQuery→ListOrganizationUsersRequest.PendingPreview"] = "vista previa interna de Inicio; no se expone por HTTP",
        ["OrganizationUserListHttpQuery→ListOrganizationUsersRequest.OnlyCompanyInvitations"] = "alcance interno; no se expone por HTTP",
        ["IntegrationCredentialListHttpQuery→ListIntegrationCredentialsRequest.Sort"] = "KAN-341: orden fijo por nombre e identificador",
        ["PlatformIntegrationCredentialListHttpQuery→ListIntegrationCredentialsRequest.Sort"] = "KAN-341: orden fijo por nombre e identificador",
        ["PlatformIntegrationCredentialListHttpQuery→ListIntegrationCredentialsRequest.Search"] = "KAN-341: la pestaña de Plataforma solamente filtra por estado",
        ["IntegrationCompanyListHttpQuery→ListIntegrationCompaniesRequest.Sort"] = "KAN-341: el selector ordena por nombre e identificador",
        ["IntegrationRoleListHttpQuery→ListIntegrationRolesRequest.Sort"] = "KAN-341: el selector ordena por nombre e identificador",
    };

    // Los value objects no se arman con un constructor: se crean desde un texto válido. Dos valores distintos por tipo.
    private static readonly Dictionary<Type, Func<int, object>> ValueObjectSamples = new()
    {
        [typeof(CurrencyCode)] = seed => CurrencyCode.Create(seed == 0 ? "ARS" : "USD").Value,
        [typeof(CultureCode)] = seed => CultureCode.Create(seed == 0 ? "es-AR" : "en").Value,
        [typeof(Email)] = seed => Email.Create($"persona{seed}@example.com").Value,
        [typeof(PhoneNumber)] = seed => PhoneNumber.Create(seed == 0 ? "+5491123456789" : "+5491187654321").Value,
    };

    [Fact]
    public void Every_to_model_fills_every_property_of_the_application_model()
    {
        var mappings = ApiAssembly.GetTypes().SelectMany(MappingMethods).ToArray();
        Assert.NotEmpty(mappings);

        var offenders = mappings
            .SelectMany(UnfilledProperties)
            .Where(key => !IntentionallyFixed.ContainsKey(key))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Copy these properties in ToModel, or list them in IntentionallyFixed with the reason: "
            + string.Join(", ", offenders));
    }

    [Fact]
    public void Every_intentionally_fixed_property_still_exists_and_is_still_fixed()
    {
        var unfilled = ApiAssembly.GetTypes().SelectMany(MappingMethods).SelectMany(UnfilledProperties).ToHashSet();

        var stale = IntentionallyFixed.Keys.Where(key => !unfilled.Contains(key)).ToArray();
        Assert.True(stale.Length == 0, "Remove these entries from IntentionallyFixed: " + string.Join(", ", stale));
    }

    // La regla de arriba hoy pasa; esto comprueba que la detección de verdad encuentra la propiedad olvidada en un
    // ToModel de instancia y en uno de extensión, y que no marca las que sí se copian.
    [Fact]
    public void Detection_finds_the_forgotten_property_in_instance_and_extension_mappings()
    {
        var found = new[] { typeof(ProbeHttpQuery), typeof(ProbeMappings) }
            .SelectMany(MappingMethods)
            .SelectMany(UnfilledProperties)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            ["ProbeHttpQuery→ProbeModel.Forgotten", "ProbeHttpRequest→ProbeModel.Forgotten"],
            found);
    }

    private static IEnumerable<MethodInfo> MappingMethods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.DeclaredOnly)
            .Where(method => method.Name == MappingMethodName && !method.IsGenericMethod
                && method.ReturnType != typeof(void));

    private static IEnumerable<string> UnfilledProperties(MethodInfo method)
    {
        var first = Invoke(method, seed: 0);
        var second = Invoke(method, seed: 1);
        var source = SourceName(method);

        return method.ReturnType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.SetMethod is not null && property.GetIndexParameters().Length == 0)
            .Where(property => Json(property.GetValue(first)) == Json(property.GetValue(second)))
            .Select(property => $"{source}→{method.ReturnType.Name}.{property.Name}");
    }

    private static object? Invoke(MethodInfo method, int seed)
    {
        var target = method.IsStatic ? null : Build(method.DeclaringType!, seed, depth: 0);
        var arguments = method.GetParameters().Select(parameter => Sample(parameter.ParameterType, seed, depth: 0));
        return method.Invoke(target, arguments.ToArray());
    }

    private static string SourceName(MethodInfo method) =>
        method.IsStatic && method.IsDefined(typeof(ExtensionAttribute))
            ? method.GetParameters()[0].ParameterType.Name
            : method.DeclaringType!.Name;

    private static string Json(object? value) => JsonSerializer.Serialize(value);

    private static object? Sample(Type type, int seed, int depth)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (ValueObjectSamples.TryGetValue(underlying, out var valueObject))
        {
            return valueObject(seed);
        }

        return SimpleSample(underlying, seed) ?? CollectionSample(underlying, seed, depth) ?? Build(underlying, seed, depth);
    }

    // Dos valores distintos por tipo: el seed 0 y el 1 nunca coinciden.
    private static object? SimpleSample(Type type, int seed) => type switch
    {
        _ when type == typeof(string) => $"valor-{seed}",
        _ when type == typeof(bool) => seed == 1,
        _ when type == typeof(Guid) => new Guid(seed + 1, 0, 0, new byte[8]),
        _ when type == typeof(DateOnly) => new DateOnly(2026, 1, 1).AddDays(seed),
        _ when type == typeof(TimeOnly) => new TimeOnly(10, seed),
        _ when type == typeof(DateTime) => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(seed),
        _ when type == typeof(DateTimeOffset) => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(seed),
        _ when type == typeof(TimeSpan) => TimeSpan.FromMinutes(seed + 1),
        _ when type.IsEnum => Enum.GetValues(type).GetValue(seed % Enum.GetValues(type).Length),
        _ when type.IsPrimitive || type == typeof(decimal) => Convert.ChangeType(seed + 2, type,
            System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };

    private static object? CollectionSample(Type type, int seed, int depth)
    {
        if (type.IsArray)
        {
            var array = Array.CreateInstance(type.GetElementType()!, 1);
            array.SetValue(Sample(type.GetElementType()!, seed, depth + 1), 0);
            return array;
        }

        if (!type.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(type))
        {
            return null;
        }

        var arguments = type.GetGenericArguments();
        if (arguments.Length == 2)
        {
            var dictionary = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments))!;
            dictionary.Add(Sample(arguments[0], seed, depth + 1)!, Sample(arguments[1], seed, depth + 1));
            return dictionary;
        }

        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(arguments[0]))!;
        list.Add(Sample(arguments[0], seed, depth + 1));
        return list;
    }

    // Un contrato o un modelo anidado: el constructor con más parámetros y después cada propiedad asignable.
    private static object? Build(Type type, int seed, int depth)
    {
        if (depth > 4 || type.IsAbstract || type.IsInterface)
        {
            return null;
        }

        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length)
            .FirstOrDefault();
        var instance = constructor is null
            ? type.IsValueType
                ? Activator.CreateInstance(type)!
                : throw new InvalidOperationException($"Add a sample for {type.FullName} to ValueObjectSamples.")
            : constructor.Invoke(constructor.GetParameters()
                .Select(parameter => Sample(parameter.ParameterType, seed, depth + 1)).ToArray());

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(property => property.SetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0))
        {
            property.SetValue(instance, Sample(property.PropertyType, seed, depth + 1));
        }

        return instance;
    }
}

internal sealed record ProbeModel(string? Copied)
{
    public int? Page { get; init; }
    public string? Forgotten { get; init; }
}

internal sealed class ProbeHttpQuery
{
    public string? Copied { get; init; }
    public int? Page { get; init; }
    public string? Forgotten { get; init; }

    public ProbeModel ToModel() => new(Copied) { Page = Page };
}

internal sealed record ProbeHttpRequest(string? Copied, int? Page, string? Forgotten);

internal static class ProbeMappings
{
    public static ProbeModel ToModel(this ProbeHttpRequest request) => new(request.Copied) { Page = request.Page };
}
