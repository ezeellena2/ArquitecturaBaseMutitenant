using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Lee juntas las fuentes instaladas con el mismo alcance global que el consumidor del pedido.</summary>
internal static class AccountDataExportFixture
{
    internal static async Task<JsonElement> ReadAsync(ApiFactory factory, Guid accountId, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var stream = new MemoryStream();
        await using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        foreach (var source in services.GetServices<IAccountDataExportSource>())
        {
            await source.WriteAsync(accountId, writer, ct);
            Assert.Null(services.GetRequiredService<ITenantContext>().TenantId);
            Assert.Equal(1, writer.CurrentDepth);
            Assert.Equal(0, writer.BytesPending);
        }
        writer.WriteEndObject();
        await writer.FlushAsync(ct);
        return JsonSerializer.Deserialize<JsonElement>(stream.ToArray());
    }
}
