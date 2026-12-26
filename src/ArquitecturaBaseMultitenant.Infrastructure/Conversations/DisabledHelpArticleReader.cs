using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Models.Help;

namespace ArquitecturaBaseMultitenant.Infrastructure.Conversations;

/// <summary>
/// Sin el módulo que trae los artículos no hay ayuda: se registra con <c>TryAdd</c> y el módulo la reemplaza con su lector. Con el
/// catálogo vacío, quien ofrece la ayuda deja de ofrecerla.
/// </summary>
internal sealed class DisabledHelpArticleReader : IHelpArticleReader
{
    public IReadOnlyList<HelpArticleMetadata> Catalog => [];

    public Task<IReadOnlyList<HelpArticleDocument>> SearchAsync(HelpArticleRequest request, HelpArticleContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<HelpArticleDocument>>([]);
}
