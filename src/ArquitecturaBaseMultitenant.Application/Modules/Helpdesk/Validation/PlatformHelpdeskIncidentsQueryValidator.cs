using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>Aplica los límites y la validación del cursor de los listados cronológicos.</summary>
internal sealed class PlatformHelpdeskIncidentsQueryValidator : CursorRequestValidator<PlatformHelpdeskIncidentsQuery>;
