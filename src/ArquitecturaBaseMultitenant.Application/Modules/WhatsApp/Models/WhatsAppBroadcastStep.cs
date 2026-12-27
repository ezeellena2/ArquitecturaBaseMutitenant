namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Qué dejó un paso de la revisión de las difusiones. Distingue avanzar de mirar una sin nada para hacer: solo lo primero justifica otro aviso
/// para ya cuando se termina el tramo.
/// </summary>
public enum WhatsAppBroadcastStep
{
    /// <summary>No queda ninguna por mirar.</summary>
    Idle,

    /// <summary>Miró una y no había nada para hacer: falta mirar las siguientes.</summary>
    Skipped,

    /// <summary>Mandó, devolvió, pausó o cerró algo: puede quedar más.</summary>
    Advanced,
}
