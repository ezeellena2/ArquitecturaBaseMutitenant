using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Capabilities;

/// <summary>Los errores de <c>CapabilityInvoker</c>, iguales para todos los canales (ADR 0074, enmienda del 2026-12-05).</summary>
public static class CapabilityErrors
{
    /// <summary>
    /// Quien llama no puede usar esa capacidad, o el pedido no cumple su esquema. Es de validación: con quien llama todavía
    /// autorizado, el canal lo devuelve como un rechazo que el modelo puede corregir (KAN-101).
    /// </summary>
    public const string NotAvailableCode = "Capabilities.Capability.NotAvailable";
    public static readonly Error NotAvailable = Error.Validation(NotAvailableCode, "That capability is unavailable.");

    public const string CompanyRequiredCode = "Capabilities.Capability.CompanyRequired";
    public static Error CompanyRequired(IReadOnlyList<CapabilityCompanyChoice> choices) =>
        Error.Validation(CompanyRequiredCode, "Choose a company.", new Dictionary<string, object?> { ["choices"] = choices });
}

/// <summary>Una empresa activa que se puede elegir para esta consulta.</summary>
public sealed record CapabilityCompanyChoice(Guid Id, string Label);
