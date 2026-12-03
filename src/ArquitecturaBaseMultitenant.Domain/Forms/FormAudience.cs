namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Para quién es el formulario (E14, decisión 50): empleados, clientes o ambos; va en el borrador y se sella con la versión.</summary>
public enum FormAudience
{
    Employees,
    Customers,
    Both,
}
