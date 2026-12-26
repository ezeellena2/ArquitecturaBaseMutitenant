namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Un formulario «Solo en la app» con el nombre por el que alguien puede pedirlo.</summary>
public sealed record FormAppOnlyNameRow(Guid DefinitionId, string Name)
{
    public override string ToString() => nameof(FormAppOnlyNameRow);
}
