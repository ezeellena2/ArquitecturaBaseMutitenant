namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El papel de un campo de las opciones (E16): un dato que se muestra y se guarda con la respuesta, o un filtro que decide qué
/// opciones ve cada persona. Lo que no lo tiene, de antes de la E16, es <see cref="Data"/>.
/// </summary>
public enum FormCatalogFieldRole
{
    Data,
    Filter,
}
