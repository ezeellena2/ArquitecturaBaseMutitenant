using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Retención efectiva de los vínculos de la persona, compartida por «Mensajes» y la exportación.</summary>
internal sealed record WhatsAppLinkCutoff(Guid LinkId, DateTime CutoffUtc)
{
    internal static IQueryable<WhatsAppLinkCutoff> Query(ApplicationDbContext db, Guid[] ids, DateTime nowUtc) =>
        db.Database.SqlQuery<WhatsAppLinkCutoff>($"""
            SELECT "LinkId", "CutoffUtc" FROM engagement.whatsapp_link_cutoffs({ids}, {nowUtc})
            """);
}
