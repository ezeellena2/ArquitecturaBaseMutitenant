using System.Resources;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Función afectada por los trabajos o mensajes demorados. Cada módulo aporta sus propios textos.</summary>
public sealed record WorkFunction(string Key, bool Noticed, ResourceManager Texts, string? RequiredFeature = null);
