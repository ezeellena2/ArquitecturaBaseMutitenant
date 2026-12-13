using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

// Se mantienen las coordenadas al nivel anterior para que las dos versiones del consumidor las sigan leyendo.
internal sealed record WhatsAppSharedLocation(decimal Latitude, decimal Longitude, decimal? AccuracyMeters, string? Address)
{
    internal StructuredRecordLocation? Point() => StructuredRecordLocation.Create(Latitude, Longitude, AccuracyMeters);
    public override string ToString() => nameof(WhatsAppSharedLocation);
}
