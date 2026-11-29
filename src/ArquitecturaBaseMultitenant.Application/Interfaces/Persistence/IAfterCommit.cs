namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Lo que un helper que corre dentro de la transacción deja para después del commit (AGENTS.md, regla 2): un aviso en el log
/// que depende de lo que se guardó, como el de un tope de correo que llegó a su marca, o la relectura de un estado en memoria
/// que no escribe, como el número de Plataforma después de marcarlo sin medio de pago. Corre recién cuando la transacción de
/// la unidad de trabajo se confirma, y un rollback lo descarta. Nunca escribe: lo que falla no deshace el commit ni corta lo
/// demás, solo queda en el log (guardado.md).
/// </summary>
public interface IAfterCommit
{
    /// <summary>Deja <paramref name="action"/> para cuando se confirme la transacción en curso.</summary>
    void Add(Action action);

    /// <summary>Deja <paramref name="action"/> para cuando se confirme la transacción en curso; recibe la cancelación del commit.</summary>
    void Add(Func<CancellationToken, Task> action);
}
