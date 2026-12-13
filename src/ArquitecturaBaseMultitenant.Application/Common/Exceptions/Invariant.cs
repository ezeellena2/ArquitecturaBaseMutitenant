namespace ArquitecturaBaseMultitenant.Application.Common.Exceptions;

/// <summary>
/// La forma de cortar en un servicio ante un estado que solo un bug puede producir:
/// <c>?? throw Invariant.Broken("…")</c>. Nunca para una regla de negocio, que devuelve <c>Result</c>
/// (<c>docs/rules/result-y-errores.md</c>): lo que dependa de lo que mandó o puede hacer una persona no es un invariante.
/// </summary>
internal static class Invariant
{
    public static InvalidOperationException Broken(string message) => new(message);
}
