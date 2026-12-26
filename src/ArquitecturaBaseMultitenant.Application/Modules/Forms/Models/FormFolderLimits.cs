using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Topes de producto y técnicos de carpetas de formularios y catálogos (E26), publicados en OpenAPI.</summary>
public static class FormFolderLimits
{
    public const int MaxFoldersPerOrganization = FormFolder.MaxPerOrganization;
    public const int MaxDepth = FormFolder.MaxDepth;
    public const int MaxSubfoldersPerRoot = FormFolder.MaxPerOrganization - 1;
    public const int MaxMenuFormsPerFolder = 100;

    /// <summary>Tope de formularios de un panel entero, repartido entre la raíz y sus subcarpetas: lo demás se ve en el listado.</summary>
    public const int MaxPanelForms = 2_000;
    public const int MaxOptionIds = 100;
    public const int MaxBatchFormIds = 200;
    public const int MaxRowFolderBadges = 3;
}
