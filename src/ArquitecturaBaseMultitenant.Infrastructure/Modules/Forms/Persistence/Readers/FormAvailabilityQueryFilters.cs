using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El filtro de disponibilidad en SQL (E17, B2), el par de <c>FormAvailabilityPolicy</c>, que decide lo mismo en memoria: cada
/// formulario de la organización con su versión activa, si la tiene y no está dado de baja. Lo borrado lo saca el filtro
/// <c>SoftDelete</c> de <see cref="FormDefinition"/>. Es privado de los readers del módulo, porque Application no expone
/// expresiones, como <see cref="FormRecordQueryFilters"/>; lo usa el envío desde el chat
/// (<c>ListActiveVersionsForAudienceAsync</c> y <c>FindActiveVersionForAudienceAsync</c>) y toda etapa que ofrezca formularios.
/// </summary>
internal static class FormAvailabilityQueryFilters
{
    /// <summary>Los formularios disponibles de la organización, cada uno con su versión activa, sin seguimiento.</summary>
    public static IQueryable<FormAvailableRow> Available(ApplicationDbContext context, Guid tenantId) =>
        Published(context, tenantId).Where(row => row.DeactivatedAtUtc == null);

    public static IQueryable<FormAvailableRow> Published(ApplicationDbContext context, Guid tenantId)
    {
        ArgumentNullException.ThrowIfNull(context);
        return from form in context.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
               join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on form.Id equals state.DefinitionId
               where state.ActiveVersionId != null
               join version in context.Set<FormVersion>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on state.ActiveVersionId equals version.Id
               select new FormAvailableRow { Form = form, Version = version, DeactivatedAtUtc = state.DeactivatedAtUtc };
    }

    /// <summary>
    /// Los dados de baja en los que esa persona cargó: «Cargar» los sigue listando con sus respuestas y «Carpeta» ofrece dónde están.
    /// </summary>
    public static IQueryable<FormAvailableRow> DeactivatedWithOwnRecords(ApplicationDbContext context, Guid tenantId, Guid memberUserId)
    {
        var own = OwnRecords(context, tenantId, memberUserId);
        return Published(context, tenantId).Where(row => row.DeactivatedAtUtc != null
            && own.Any(record => record.DefinitionId == row.Form.Id));
    }

    /// <summary>Las respuestas de esa persona sin las que reemplazó una corrección; las anuladas sí están.</summary>
    public static IQueryable<FormRecord> OwnRecords(ApplicationDbContext context, Guid tenantId, Guid memberUserId) =>
        context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.RespondentUserId == memberUserId && record.SupersededAtUtc == null);

    /// <summary>Un formulario disponible con su versión activa; con inicializadores, así EF compone encima filtros y órdenes.</summary>
    internal sealed class FormAvailableRow
    {
        public FormDefinition Form { get; init; } = null!;
        public FormVersion Version { get; init; } = null!;
        public DateTime? DeactivatedAtUtc { get; init; }
    }
}
