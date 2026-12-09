using System.Reflection;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>Conserva el nombre público de un esquema cuando cambia el nombre de su tipo CLR.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class HttpContractSchemaNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public static string? Read(Type type) => type.GetCustomAttribute<HttpContractSchemaNameAttribute>()?.Name;
}
