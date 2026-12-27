namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Constantes de identificación, presupuesto, esfuerzo inicial y retención del módulo Asistente.</summary>
public static class AssistantFeature
{
    public const string Key = "assistant";
    public const string DefaultEffort = "Low";
    public const int DefaultDailyMessageLimit = 50;
    public const decimal DefaultMonthlyOrganizationBudget = 100m;
    public const decimal DefaultMonthlyPersonalBudget = 50m;
    public const int DefaultRetentionDays = 30;

    /// <summary>Las conversaciones del Inicio se guardan de 1 a 30 días («Privacidad y retención» de Plataforma, 272).</summary>
    public const int MaxRetentionDays = 30;
}
