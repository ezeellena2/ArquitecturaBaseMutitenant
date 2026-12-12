using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

public interface IFormPdfRenderer
{
    Stream Render(FormPdfContent content, CancellationToken ct);
}
