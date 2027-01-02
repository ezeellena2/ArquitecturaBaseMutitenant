using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Transporta un correo renderizado entre la plantilla y el canal de entrega; su representación textual oculta datos sensibles.</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody)
{
    /// <summary>
    /// El remitente de «Nombre y correos» (273), que el canal lee al mandar: no viaja en la cola, así un cambio alcanza a lo
    /// que espera. Null toma el de la configuración de arranque.
    /// </summary>
    [JsonIgnore]
    public string? FromName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EmailAttachment>? Attachments { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EmailNoticeLocation? NoticeLocation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EmailNoticeRole? NoticeRole { get; init; }

    /// <summary>La respuesta de un aviso de Formularios: si se anuló o se corrigió antes de salir, el canal no lo manda.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? NoticeRecordId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DispatchPolicy { get; init; }

    /// <summary>El canal le suma el logo de la organización al mandarlo. Una versión que no lo conoce manda el nombre.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OrganizationLogo { get; init; }

    /// <summary>El logo ya leído, que va adentro del correo.</summary>
    [JsonIgnore]
    public EmailInlineImage? InlineLogo { get; init; }

    public override string ToString() => "EmailMessage [redacted]";
}

/// <summary>Una imagen del cuerpo, que el HTML nombra por <paramref name="ContentId"/>.</summary>
public sealed record EmailInlineImage(string ContentId, byte[] Bytes, string MediaType)
{
    public override string ToString() => nameof(EmailInlineImage);
}

/// <summary>Referencia privada para revalidar una ubicación que aparece en el texto antes de despachar.</summary>
public sealed record EmailNoticeLocation(Guid RecordId, Guid? LocationAccountId);

/// <summary>El correo de un rol revalida a ese miembro dentro de la organización de la fila de salida.</summary>
public sealed record EmailNoticeRole(Guid RoleId, Guid UserId);

/// <summary>La cola conserva el vínculo. El canal abre el contenido al despachar dentro de la organización del mensaje.</summary>
public sealed record EmailAttachment(Guid FileId, string FileName, string MediaType)
{
    [JsonIgnore]
    public Stream? Content { get; init; }

    public override string ToString() => nameof(EmailAttachment);
}
