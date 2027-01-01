namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Los dos plazos vigentes y la versión de la configuración que los suministró.</summary>
internal sealed record ModuleTermsRow(int TrialDays, int NoticeDays, uint Version)
{
    internal static bool InRange(int days) => Domain.Settings.PlatformSettings.IsModuleTermValid(days);
}

/// <summary>Una publicación conserva su fecha civil, su instante, el preaviso y la revisión usada al publicarla.</summary>
internal sealed record ModulePublishedPriceRow(ModulePriceRow Price, string TimeZoneId, int NoticeDays,
    DateTime NoticeDueAtUtc, uint TermsRevision);

/// <summary>El lector devuelve a lo sumo dos precios, nunca el historial completo ni los motivos internos.</summary>
internal sealed record ModulePriceSnapshotRow(ModuleTermsRow Terms, ModulePublishedPriceRow? Current, ModulePublishedPriceRow? Next);

/// <summary>La fecha mínima para una nueva publicación no modifica las versiones ya publicadas.</summary>
internal sealed record ModulePriceCatalogRow(ModuleTermsRow Terms, ModulePriceWindow Window, ModulePublishedPriceRow? Current,
    ModulePublishedPriceRow? Next);
