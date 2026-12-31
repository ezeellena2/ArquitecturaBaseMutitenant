using System.ComponentModel.DataAnnotations;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>La configuración de WhatsApp que se carga al desplegar: el número y las claves de Meta, y los topes técnicos.</summary>
internal sealed class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";
    public string? PhoneNumberId { get; init; }
    public string? BusinessAccountId { get; init; }
    public string? DisplayPhoneNumber { get; init; }
    public string? AccessToken { get; init; }
    public string? AppSecret { get; init; }
    public string? VerifyToken { get; init; }
    /// <summary>La app de Meta del alta embebida y su configuración de Facebook Login for Business.</summary>
    public string? AppId { get; init; }
    /// <summary>Abre el alta cuando todas las imágenes admitidas entienden plantillas con PDF y pasó la prueba real de Meta.</summary>
    public bool EnableDocumentTemplateCreation { get; init; }
    public string? EmbeddedSignupConfigId { get; init; }
    public bool HasWebhookSecrets => !string.IsNullOrWhiteSpace(AppSecret) && !string.IsNullOrWhiteSpace(VerifyToken);
    public string GraphApiVersion { get; init; } = "v26.0";
    /// <summary>Destinos HTTPS exactos o por subdominio a los que se permite enviar el token en la descarga de medios.</summary>
    public string[] MediaHosts { get; set; } = ["lookaside.fbsbx.com", "*.fbcdn.net", "mmg.whatsapp.net"];
    /// <summary>
    /// Respaldo de los países que reciben códigos mientras Plataforma no guarda los suyos en la configuración de WhatsApp (270);
    /// se borra en el despliegue siguiente (0060).
    /// </summary>
    public string[] AllowedCountries { get; set; } = ["AR"];
    [Range(1, 10000)] public int DailyAuthCodeLimit { get; init; } = 100;
    [Range(typeof(decimal), "0", "1")] public decimal ProtectedAuthCodeFraction { get; init; } = 0.2m;
    [Range(1, 10000)] public int DailyNewAuthCodeIpLimit { get; init; } = 20;
    /// <summary>Los códigos que una cuenta pide desde Mi cuenta en las últimas 24 horas (ADR 0063).</summary>
    [Range(1, 10000)] public int DailyAccountCodeLimit { get; init; } = 10;
    [Range(6, 300)] public int RetryDelaySeconds { get; init; } = 6;
    [Range(1, 3600)] public int InboundLeaseSeconds { get; init; } = 120;
    [Range(1, 100)] public int InboundMaxAttempts { get; init; } = 8;
    [Range(1, 3600)] public int ChannelRefreshSeconds { get; init; } = 30;
    public bool ProcessInboundInBackground { get; init; } = true;
    public bool SendArgentineMobilesWithoutNine { get; init; }
    public WhatsAppTemplateOptions Templates { get; init; } = new();
}

/// <summary>El nombre en Meta de cada plantilla propia de la plataforma.</summary>
internal sealed class WhatsAppTemplateOptions
{
    public string LoginCode { get; init; } = "codigo_ingreso";
    public string Invitation { get; init; } = "invitacion_organizacion";
    public string LoginMethodChanged { get; init; } = "aviso_metodo_ingreso";
    public string ReviewLoginMethods { get; init; } = "revisa_metodos_ingreso";
    public string DeletionRequested { get; init; } = "baja_cuenta_pedida";
    public string DeletionCancelled { get; init; } = "baja_cuenta_cancelada";
    public string AccountDeleted { get; init; } = "cuenta_eliminada";
    public string DeletionRequestedByPlatform { get; init; } = "baja_cuenta_plataforma";
    public string DeletionRequestedSuspended { get; init; } = "baja_cuenta_plataforma_suspendida";
    public string RecoveryReceived { get; init; } = "recuperacion_recibida";
    public string RecoveryApproved { get; init; } = "recuperacion_aprobada";
    public string RecoveryRejected { get; init; } = "recuperacion_rechazada";
    public string RecoveryRequested { get; init; } = "recuperacion_aviso_cuenta";
    public string OrganizationApproved { get; init; } = "organizacion_aprobada";
    public string OrganizationRejected { get; init; } = "organizacion_rechazada";
    public string PublicPageModerated { get; init; } = "pagina_publica_moderada";
    public string HelpdeskUpdate { get; init; } = "soporte_novedad";
}
