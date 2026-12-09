using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Verifica y escribe los bytes fuera de la UoW. El módulo confirma el diario después del commit de su vínculo.</summary>
public interface IFileIntake
{
    Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct);
    Task ConfirmAsync(VerifiedFile file, CancellationToken ct);
    Task DiscardAsync(VerifiedFile file, CancellationToken ct);
}
