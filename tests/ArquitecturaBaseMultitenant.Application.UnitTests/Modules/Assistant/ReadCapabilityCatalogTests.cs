using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Las 19 lecturas del catálogo (ADR 0074, KAN-335 B2): cada <c>ReadSource</c> registrado una vez, las claves de siempre sin
/// repetirse y cada parámetro con un tipo del esquema cerrado.
/// </summary>
public sealed class ReadCapabilityCatalogTests
{
    private static readonly string[] ParameterTypes = ["integer", "uuid", "utc", "month", "string"];

    [Fact]
    public void Every_read_source_is_registered_once_and_no_source_is_left_out()
    {
        var declared = typeof(AssistantModule).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(IReadCapabilitySource))).ToArray();
        var registered = Registered().Select(descriptor => descriptor.ImplementationType).ToArray();

        Assert.All(registered, Assert.NotNull);
        Assert.Equal(registered.Length, registered.Distinct().Count());
        Assert.Equal(declared.Select(type => type.FullName).Order(StringComparer.Ordinal), registered.Select(type => type!.FullName).Order(StringComparer.Ordinal));
        Assert.All(declared, type => Assert.EndsWith("ReadSource", type.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void The_catalog_has_the_nineteen_reads_with_their_keys_access_and_typed_parameters()
    {
        var capabilities = Registered().SelectMany(descriptor => Instance(descriptor.ImplementationType!).Capabilities).ToArray();

        Assert.Equal(19, capabilities.Length);
        Assert.Equal(19, capabilities.Select(capability => capability.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(9, capabilities.Count(capability => capability.Access == Access.Business));
        Assert.Equal(6, capabilities.Count(capability => capability.Access == Access.Platform));
        Assert.Equal(3, capabilities.Count(capability => capability.Access == Access.Consumer));
        Assert.Single(capabilities, capability => capability.Key == "help_article" && capability.Access is null);
        Assert.Equal(
            ["help_article", "my_account", "my_interactions", "my_organizations", "org_audit", "org_companies", "org_company_members",
             "org_find_person", "org_invitations", "org_pending", "org_role_members", "org_roles", "org_users", "platform_accounts",
             "platform_assistant_usage", "platform_find_organization", "platform_organizations", "platform_recoveries", "platform_security"],
            capabilities.Select(capability => capability.Key).Order(StringComparer.Ordinal));
        Assert.All(capabilities, capability =>
        {
            Assert.Equal(1, capability.Version);
            Assert.Equal(capability.Parameters.Count, capability.Parameters.Select(parameter => parameter.Name).Distinct(StringComparer.Ordinal).Count());
            Assert.All(capability.Parameters, parameter => Assert.Contains(parameter.Type, ParameterTypes));
            var schema = CapabilitySchema.Of(capability.Parameters);
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            var fields = schema.GetProperty("properties");
            Assert.False(fields.TryGetProperty("userId", out _));
            Assert.False(fields.TryGetProperty("tenantId", out _));
            Assert.False(fields.TryGetProperty("url", out _));
            Assert.False(fields.TryGetProperty("sql", out _));
            if (fields.TryGetProperty("pageSize", out var size)) Assert.Equal(CapabilityLimits.PageRows, size.GetProperty("maximum").GetInt32());
        });
        Assert.Equal(["roles.read", "users.read"], capabilities.Single(capability => capability.Key == "org_role_members").Permissions);
    }

    private static ServiceDescriptor[] Registered() =>
        [.. new ServiceCollection().AddApplication().AddAssistantModule().Where(descriptor => descriptor.ServiceType == typeof(IReadCapabilitySource))];

    /// <summary>Las lecturas son datos fijos: no dependen de lo que se inyecta.</summary>
    private static IReadCapabilitySource Instance(Type type) => (IReadCapabilitySource)Activator.CreateInstance(type,
        type.GetConstructors().Single().GetParameters().Select(_ => (object?)null).ToArray())!;
}
