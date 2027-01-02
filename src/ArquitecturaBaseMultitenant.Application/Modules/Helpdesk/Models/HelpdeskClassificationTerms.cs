using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Condiciones vigentes de Plataforma para ofrecer o autorizar una clasificación. No contienen la clave.</summary>
internal sealed record HelpdeskClassificationTerms(Guid OperatorId, uint ConnectionVersion, uint SettingsVersion,
    Money Daily, Money Monthly, Money Maximum)
{
    public override string ToString() => nameof(HelpdeskClassificationTerms);
}
