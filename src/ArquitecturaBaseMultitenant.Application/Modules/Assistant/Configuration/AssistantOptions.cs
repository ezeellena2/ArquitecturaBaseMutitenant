namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;

/// <summary>Configuración técnica y de convivencia de despliegues del módulo Asistente.</summary>
public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";
    public AssistantPlatformOptions Platform { get; set; } = new();
    public AssistantChannelOptions Channel { get; set; } = new();
    public AssistantContextOptions Context { get; set; } = new();
    public AssistantDocumentOptions Documents { get; set; } = new();
    public AssistantAuthoringOptions Authoring { get; set; } = new();
    public bool TurnWorkerEnabled { get; set; } = true;
    public bool UseFakeChatClient { get; set; }
    public bool IsolatedE2E { get; set; }
    public TimeSpan TurnTimeout { get; set; } = TimeSpan.FromMinutes(3);
    public TimeSpan LeaseDuration { get; internal set; } = TimeSpan.FromSeconds(45);
    /// <summary>
    /// Lo que la reserva del descubrimiento retiene un turno hasta que el claim de la misma copia lo extiende a
    /// <see cref="LeaseDuration"/> (KAN-120): si la copia falla antes del claim (una caída breve de la base, un deploy), otra vuelta
    /// lo retoma a los pocos segundos.
    /// </summary>
    public TimeSpan ReservationLeaseDuration { get; internal set; } = TimeSpan.FromSeconds(10);
    public TimeSpan LeaseHeartbeatInterval { get; internal set; } = TimeSpan.FromSeconds(10);
    public TimeSpan FinalizationTimeout { get; internal set; } = TimeSpan.FromSeconds(15);
    public TimeSpan ProviderTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan StreamHeartbeatInterval { get; internal set; } = TimeSpan.FromSeconds(15);
    public TimeSpan UnconfirmedFileGrace { get; internal set; } = TimeSpan.FromHours(24);
    public AssistantUploadOptions Uploads { get; set; } = new();
    public override string ToString() => "AssistantOptions { [REDACTED] }";
}

/// <summary>
/// El lugar de las subidas del Inicio en cada copia (ADR 0064 §4, <c>Assistant:Uploads:*</c>): además del lugar de cada
/// persona, las que corren a la vez, las que esperan y cuántas de esas puede ocupar una organización, y el plazo del cuerpo.
/// Valores de piloto.
/// </summary>
public sealed class AssistantUploadOptions
{
    public int ConcurrencyLimit { get; set; } = 4;
    public int QueueLimit { get; set; } = 8;
    public int QueuePerOrganization { get; set; } = 2;
    public TimeSpan BodyTimeout { get; set; } = TimeSpan.FromSeconds(120);
}

/// <summary>Clave técnica de proveedor configurada para Plataforma en el módulo Asistente.</summary>
public sealed class AssistantPlatformOptions
{
    public string? ApiKey { get; set; }
    public override string ToString() => "AssistantPlatformOptions { [REDACTED] }";
}

/// <summary>Modelos de proveedor asignados a la atención y autoría del Asistente en canales conversacionales.</summary>
public sealed class AssistantChannelOptions
{
    public string? ProviderModelId { get; set; }
    /// <summary>La plataforma fija este ID cuando el mismo modelo del canal supera la calificación de autoría.</summary>
    public string? AuthoringQualifiedProviderModelId { get; set; }
    /// <summary>Habilita que un empleado le pregunte a su Asistente por WhatsApp cuando todas las copias leen el motor 8 (ADR 0060).</summary>
    public bool PersonQuestionsEnabled { get; set; }
    /// <summary>
    /// Habilita que esa persona confirme un cambio con un botón de WhatsApp, cuando todas las copias ya atienden
    /// <c>whatsapp.save-assistant-action</c> (ADR 0060). Sin <see cref="PersonQuestionsEnabled"/> no hace nada.
    /// </summary>
    public bool PersonActionsEnabled { get; set; }
    /// <summary>
    /// Desde cuándo la pantalla del permiso avisa que también se confirman cambios. Quien permitió su WhatsApp antes solo consulta, hasta que
    /// lo corte y lo vuelva a permitir. Es obligatoria con <see cref="PersonActionsEnabled"/>.
    /// </summary>
    public DateTimeOffset? PersonActionsAllowedSinceUtc { get; set; }

    internal bool OffersActions(DateTime allowedAtUtc) =>
        PersonActionsEnabled && PersonActionsAllowedSinceUtc is { } since && allowedAtUtc >= since.UtcDateTime;
}

/// <summary>Modelo de proveedor configurado para extraer información de documentos en el módulo Asistente.</summary>
public sealed class AssistantDocumentOptions
{
    public string? ProviderModelId { get; set; }
}

/// <summary>Modelo de Inicio calificado explícitamente por Plataforma para preparar formularios o catálogos.</summary>
public sealed class AssistantAuthoringOptions
{
    public string? ProviderModelId { get; set; }
    /// <summary>Habilitar cuando las copias desplegadas ya leen el checkpoint del motor 5 y se aplicó su esquema (ADR 0060).</summary>
    public bool HomeHandoffWritesEnabled { get; set; }
}

/// <summary>Habilita escribir turnos del motor 6 con referencia de pantalla cuando todas las copias desplegadas ya lo leen (ADR 0060).</summary>
public sealed class AssistantContextOptions
{
    public bool WritesEnabled { get; set; }
}
