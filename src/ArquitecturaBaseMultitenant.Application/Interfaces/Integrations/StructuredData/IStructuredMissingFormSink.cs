using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Registra un tema que todavía no tiene formulario en la organización del canal.</summary>
public interface IStructuredMissingFormSink
{
    Task RecordAsync(StructuredMissingForm missingForm, CancellationToken ct);
}
