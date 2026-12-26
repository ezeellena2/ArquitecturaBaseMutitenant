namespace ArquitecturaBaseMultitenant.Domain;

/// <summary>Solo en la copia de descarte: prende una regla rota.</summary>
public static class Mutante
{
    private static readonly string[] Prendidos = (Environment.GetEnvironmentVariable("MUTANTE") ?? string.Empty).Split('_', StringSplitOptions.RemoveEmptyEntries);
    public static bool Es(string id) => Prendidos.Contains(id, StringComparer.Ordinal);
}
