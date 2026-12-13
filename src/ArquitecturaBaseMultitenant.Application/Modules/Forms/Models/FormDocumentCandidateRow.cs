using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Datos sellados para filtrar candidatos antes de permitir la lectura.</summary>
public sealed record FormDocumentCandidateRow(FormStoredPublishedVersionRow Version, FormReading Reading);
