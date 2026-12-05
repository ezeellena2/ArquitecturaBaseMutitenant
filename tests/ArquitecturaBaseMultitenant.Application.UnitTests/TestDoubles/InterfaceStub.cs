using System.Reflection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

/// <summary>
/// Doble de cualquier interfaz que contesta solo los miembros que la prueba nombra, por nombre de método (las propiedades, como
/// <c>get_UserId</c>); lo que no nombra falla con <see cref="NotSupportedException"/>, así una llamada inesperada no pasa callada.
/// </summary>
public class InterfaceStub : DispatchProxy
{
    private Dictionary<string, Func<object?[], object?>> _answers = [];

    internal static T Of<T>(Dictionary<string, Func<object?[], object?>> answers) where T : class
    {
        var proxy = Create<T, InterfaceStub>();
        ((InterfaceStub)(object)proxy)._answers = answers;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod is not null && _answers.TryGetValue(targetMethod.Name, out var answer)
            ? answer(args ?? [])
            : throw new NotSupportedException(targetMethod?.Name);
}
