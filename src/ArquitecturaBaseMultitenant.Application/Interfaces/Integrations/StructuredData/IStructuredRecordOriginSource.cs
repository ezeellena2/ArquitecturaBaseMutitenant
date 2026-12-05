using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// De dónde vino una respuesta guardada, para el detalle que arma otra área sin conocer el canal (E15, B7, 267 y precisión 10): con
/// la clave de origen que dejó la captura, quién mandó el formulario y cuándo y, si quien mira puede ver esa bandeja, la conversación.
/// El permiso de la bandeja lo decide el canal, así el área que lee no nombra uno de WhatsApp. Sin el canal (módulo no instalado o
/// apagado para la organización) no hay origen.
/// </summary>
public interface IStructuredRecordOriginSource
{
    /// <summary>
    /// El origen de la respuesta con esa clave en la organización del claim; <c>null</c> si la clave no es de este canal, no existe o
    /// no hay canal.
    /// </summary>
    Task<StructuredRecordOrigin?> FindAsync(string sourceKey, CancellationToken ct);
}
