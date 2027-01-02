namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Se edita solo cuando todos los lectores del entorno entienden el emoji (ADR 0060). El canal se abre aparte.</summary>
internal sealed record FormIconAvailability(bool EditingEnabled, bool InWhatsApp = false);
