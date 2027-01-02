using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Una fila del listado. <see cref="OptionsCount"/>: en uno a mano, todas sus opciones, también las dadas de baja, aunque no se
/// pueda usar; en uno de miembros o de contactos, <c>null</c>: el listado no los cuenta.
/// </summary>
public sealed record FormCatalogRow(Guid Id, string Name, string? Description, FormCatalogSource Source, FormCatalogValueType ValueType,
    int? OptionsCount, bool IsActive, bool Usable, FormCatalogUnusableReason? UnusableReason, int? UsedByCount)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IconEditingEnabled { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsProposal { get; init; }

    public IReadOnlyList<FormFolderBadge> Folders { get; init; } = [];
    public int FolderCount { get; init; }
}

/// <summary>Solo lo que dice el resumen del listado («7 catálogos · 6 activos», 262).</summary>
public sealed record FormCatalogFilterCountsResponse(int All, int Active);
