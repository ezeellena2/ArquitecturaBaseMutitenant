using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

[Collection(ApiTestGroup.Name)]
public sealed class DispatchMessageReaderTests(ApiFactory factory)
{
    [Fact]
    public async Task Every_installed_contract_has_one_consumer_and_a_route_in_both_directions()
    {
        var registered = new List<Type>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            registered.AddRange(services.Select(descriptor => descriptor.ServiceType)
                .Where(type => type.IsConstructedGenericType && type.GetGenericTypeDefinition() == typeof(IQueuedMessageConsumer<>))
                .Select(type => type.GenericTypeArguments[0]))));
        var catalog = host.Services.GetRequiredService<QueuedMessageCatalog>();
        var reader = new DispatchMessageReader(catalog);
        Assert.Equal(catalog.All.Select(d => d.MessageType).OrderBy(t => t.FullName, StringComparer.Ordinal),
            registered.OrderBy(t => t.FullName, StringComparer.Ordinal));
        Assert.Equal(catalog.All.Select(d => d.Queue).Distinct().Order(StringComparer.Ordinal),
            catalog.Listeners.Select(listener => listener.QueueName).Append(QueuedMessageDefinition.DefaultQueue).Order(StringComparer.Ordinal));
        Assert.All(catalog.Listeners, listener => Assert.True(listener.MaxParallelMessages > 0));

        await using var scope = host.Services.CreateAsyncScope();
        foreach (var definition in catalog.All)
        {
            var serviceType = typeof(IQueuedMessageConsumer<>).MakeGenericType(definition.MessageType);
            Assert.Single(scope.ServiceProvider.GetServices(serviceType));
            Guid? tenantId = definition.RunsAsPlatform ? null : Guid.NewGuid();
            var bytes = OriginalBody(definition.MessageType, tenantId);
            var result = reader.Read(definition.Identity, 1, definition.Queue, tenantId, bytes);
            Assert.Equal(DispatchReadStatus.Ready, result.Status);
            Assert.Same(definition, result.Definition);
            Assert.IsType(definition.MessageType, result.Message);
            Assert.Equal(tenantId, result.Message!.TenantId);
            Assert.Equal(DispatchReadStatus.Invalid,
                reader.Read(definition.Identity, 1, definition.Queue, Guid.NewGuid(), bytes).Status);
        }
    }

    [Fact]
    public void A_future_version_or_missing_module_is_deferred_without_activating_a_type()
    {
        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        var reader = new DispatchMessageReader(catalog);
        var files = catalog.GetRequired(typeof(DeleteStoredFiles));
        var future = reader.Read(files.Identity, 2, files.Queue, null, "opaque"u8);
        Assert.Equal(DispatchReadStatus.Unknown, future.Status);
        Assert.Null(future.Message);
        var empty = new DispatchMessageReader(new QueuedMessageCatalog([]));
        Assert.Equal(DispatchReadStatus.Unknown, empty.Read(files.Identity, 1, files.Queue, null, "opaque"u8).Status);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(typeof(DeleteStoredFiles).FullName!, 1, files.Queue, null, "{}"u8).Status);
    }

    [Fact]
    public void A_platform_signal_must_not_carry_an_organization_even_when_both_sources_agree()
    {
        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        var reader = new DispatchMessageReader(catalog);
        var signal = catalog.GetRequired(typeof(DrainOutbox));
        var id = Guid.NewGuid();
        var body = JsonSerializer.SerializeToUtf8Bytes(new DrainOutbox(id));
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(signal.Identity, 1, signal.Queue, id, body).Status);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(signal.Identity, 1, signal.Queue, null, body).Status);
        var compatible = reader.Read(signal.Identity, 1, signal.Queue, null, """{"TenantId":null,"Future":123}"""u8);
        Assert.IsType<DrainOutbox>(compatible.Message);
    }

    [Fact]
    public void Invalid_headers_incomplete_bodies_and_duplicate_properties_fail_closed()
    {
        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        var reader = new DispatchMessageReader(catalog);
        var files = catalog.GetRequired(typeof(DeleteStoredFiles));
        var body = JsonSerializer.SerializeToUtf8Bytes(new DeleteStoredFiles(null, [Guid.NewGuid()]));
        Assert.Equal(DispatchReadStatus.Ready, reader.Read(files.Identity, 1, files.Queue, null, body).Status);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(files.Identity, 0, files.Queue, null, body).Status);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(files.Identity, 1, "work", null, body).Status);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(files.Identity, 1, files.Queue, Guid.Empty, body).Status);
        foreach (var malformed in new[] { "", "{", "null", "{}", """{"TenantId":null,"FileIds":null}""",
            """{"TenantId":null,"TenantId":null,"FileIds":[]}""" })
        {
            var result = reader.Read(files.Identity, 1, files.Queue, null, System.Text.Encoding.UTF8.GetBytes(malformed));
            Assert.Equal(DispatchReadStatus.Invalid, result.Status);
            Assert.Null(result.Message);
        }
    }

    // Sin los parámetros opcionales posteriores, como los turnos históricos sin TurnId (ADR 0060).
    private static byte[] OriginalBody(Type type, Guid? tenantId)
    {
        var fields = new Dictionary<string, object?> { [nameof(IQueuedMessage.TenantId)] = tenantId };
        foreach (var parameter in Assert.Single(type.GetConstructors()).GetParameters())
        {
            if (parameter.HasDefaultValue || parameter.Name == nameof(IQueuedMessage.TenantId)) continue;
            fields[parameter.Name!] = parameter.ParameterType switch
            {
                var t when t == typeof(Guid) => Guid.NewGuid(),
                var t when t == typeof(IReadOnlyList<Guid>) => new[] { Guid.NewGuid() },
                var t when t == typeof(DateTime) => new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc),
                // Lo demás que admite un mensaje (QueuedMessageShapeTests): lo que puede faltar, una opción, un número o un sí o no.
                var t when Nullable.GetUnderlyingType(t) is not null => null,
                var t when t.IsEnum => Enum.GetValues(t).GetValue(0),
                var t when t.IsPrimitive || t == typeof(decimal) => Activator.CreateInstance(t),
                _ => throw new InvalidOperationException($"{type.Name}.{parameter.Name}")
            };
        }
        return JsonSerializer.SerializeToUtf8Bytes(fields);
    }
}
