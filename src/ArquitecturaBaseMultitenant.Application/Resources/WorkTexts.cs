using System.Resources;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>Textos de los trabajos y las funciones del núcleo. Cada módulo proporciona su propio catálogo de recursos.</summary>
public static class WorkTexts
{
    public static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Work", typeof(WorkTexts).Assembly);
}
