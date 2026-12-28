using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Legal;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Escribe el documento por secciones. Cada módulo incorporado participa aunque la función esté apagada.</summary>
internal sealed class DataExportWriter(IEnumerable<IAccountDataExportSource> sources, TimeProvider clock)
{
    internal async Task WriteAsync(DataExportClaim export, Utf8JsonWriter writer, CancellationToken ct)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", 1);
        writer.WriteString("requestedAtUtc", export.RequestedAtUtc);
        writer.WriteString("generatedAtUtc", clock.GetUtcNow().UtcDateTime);
        foreach (var source in sources)
        {
            await source.WriteAsync(export.UserId, writer, ct);
            await writer.FlushAsync(ct);
        }
        writer.WriteEndObject();
    }
}
