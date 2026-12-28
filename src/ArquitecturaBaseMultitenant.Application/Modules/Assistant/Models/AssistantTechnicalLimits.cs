using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Los topes técnicos del Asistente, iguales para todos: no son reglas de negocio y por eso no se cambian en una pantalla.</summary>
public static class AssistantTechnicalLimits
{
    public static IReadOnlyList<string> AttachmentMediaTypes { get; } = Array.AsReadOnly(FileMediaTypes.Images.Append(FileMediaTypes.Pdf).ToArray());
    public static IReadOnlyList<string> BusinessAttachmentMediaTypes { get; } = Array.AsReadOnly(
        AttachmentMediaTypes.Concat([FileMediaTypes.WordOpenXml, FileMediaTypes.ExcelOpenXml, FileMediaTypes.Csv]).ToArray());
    public const int MaxAudioBytes = 1_000_000;
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;
    public const int MaxAttachments = 5;
    /// <summary>Máximo de adjuntos pendientes sin asociar a un mensaje en una misma conversación (KAN-79).</summary>
    public const int MaxUnboundAttachmentsPerConversation = MaxAttachments;
    /// <summary>
    /// Los pendientes que cuentan para <see cref="MaxUnboundAttachmentsPerConversation"/>: los subidos en esta ventana técnica, que
    /// cubre las subidas de un envío (hasta <see cref="MaxAttachments"/>, con 120 s de cuerpo cada una) y su mensaje. Uno más viejo
    /// quedó de un envío cortado (una recarga, un corte de red, un 409 o un 429): nadie lo ve ni lo puede borrar, así que no frena
    /// las subidas nuevas.
    /// </summary>
    public static readonly TimeSpan UnboundAttachmentWindow = TimeSpan.FromMinutes(10);
    /// <summary>Un adjunto que sigue sin mensaje después de esto lo borra la retención, con su archivo (ADR 0064 §5).</summary>
    public static readonly TimeSpan UnboundAttachmentLifetime = TimeSpan.FromHours(24);
    /// <summary>Los campos de una propuesta de una acción, como mucho (ADR 0068 §12).</summary>
    public const int MaxProposalFields = 40;
    /// <summary>Enlaces «Ver…» que muestra una respuesta del Asistente como máximo.</summary>
    public const int MaxMessageSources = 3;
    /// <summary>Opciones tocables que puede ofrecer una respuesta del Asistente como máximo.</summary>
    public const int MaxMessageChoices = 10;
    /// <summary>Consultas distintas registradas en el contexto de una respuesta del Asistente.</summary>
    public const int MaxContextQueries = 16;
    public const long MaxProviderPayloadBytes = 32L * 1024 * 1024;
    public const int QuickRows = Application.Models.Capabilities.CapabilityLimits.PageRows;
    /// <summary>Las filas de un reporte que ve el modelo en el turno, como mucho (ADR 0074, pilar 2); la tarjeta muestra <see cref="QuickRows"/>.</summary>
    public const int ReportRows = CapabilityLimits.ReportRows;
    /// <summary>Las filas de la descarga de un reporte, como mucho (D4, como el Excel de la E15); más es <c>Assistant.Report.TooManyRows</c>.</summary>
    public const int ReportExportRows = 10_000;
    /// <summary>
    /// Lotes que lee como mucho una página de conversaciones para completarse cuando las que citan una cuenta borrada no salen
    /// (KAN-51). Al llegar al tope devuelve lo que juntó con <c>hasMore</c> y el cursor, y la página siguiente sigue desde ahí.
    /// </summary>
    public const int ConversationListBatches = 10;
    public const int SmallQuickPageSize = Application.Models.Capabilities.CapabilityLimits.SmallPageRows;
    public const int RemainingMessagesNotice = 10;
    public const int BudgetNearPercent = Domain.Assistant.AssistantBudgetAlert.NearThreshold;
    public const int BudgetReachedPercent = Domain.Assistant.AssistantBudgetAlert.ReachedThreshold;
    public const decimal BudgetNearFraction = BudgetNearPercent / 100m;
    public const int MaxInputTokens = 51200;
    /// <summary>Cota conservadora de tokens por página de un PDF (coincide con el tope visual de una imagen).</summary>
    public const long PdfTokensPerPage = 8192;
    /// <summary>Máximo de páginas de un PDF, derivado de <see cref="MaxInputTokens"/> (KAN-69).</summary>
    public const int MaxPdfPages = (int)(MaxInputTokens / PdfTokensPerPage);
    public const int MaxOutputTokens = 2048;
    public const int AuthoringMaxOutputTokens = 8192;
    public const int TitleMaxOutputTokens = 64;
    // Includes the title call. Admission/reservations and the provider loop are supplied by T05/T06.
    public const int MaxCallsPerTurn = 5;
    /// <summary>
    /// Llamadas a herramientas que el modelo puede pedir en un mismo paso (KAN-96), aparte de los pasos del turno: alcanzan para
    /// mirar varias áreas a la vez y repetir alguna. Lo que devuelve una y no entra en <see cref="MaxInputTokens"/> vuelve al
    /// proveedor como un aviso.
    /// </summary>
    public const int MaxToolCallsPerStep = 16;
    /// <summary>
    /// ADR 0064 §12 y KAN-708: los turnos que una copia corre a la vez en la cola <c>assistant</c>. Un turno casi solo espera al
    /// proveedor (pide conexión de la base solo mientras dura cada sentencia, ADR 0076 §6), así que con dos copias alcanzan las
    /// 50 consultas a la vez de la clave de Plataforma. Quién usa esos lugares lo deciden los topes de Plataforma por organización
    /// y por clave (<see cref="Domain.Assistant.AssistantTurnPlaces"/>): una consulta sin lugar no ocupa el oyente.
    /// </summary>
    public const int TurnsPerCopy = 25;
}
