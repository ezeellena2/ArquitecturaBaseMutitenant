using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using MimeKit;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>Construye el mensaje MIME con remitente, destinatario y cuerpos HTML y texto. Lo comparten el transporte SMTP y el pickup para que ambos entreguen el mismo contenido.</summary>
internal static class MimeMessageFactory
{
    public static MimeMessage Create(EmailMessage message, SmtpOptions sender)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(message.FromName ?? sender.FromName, sender.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        var body = new BodyBuilder
        {
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody,
        };
        if (message.InlineLogo is { } logo)
            body.LinkedResources.Add("logo", logo.Bytes, ContentType.Parse(logo.MediaType)).ContentId = logo.ContentId;
        foreach (var attachment in message.Attachments ?? [])
            body.Attachments.Add(new MimePart(ContentType.Parse(attachment.MediaType))
            {
                FileName = attachment.FileName,
                Content = new MimeContent(attachment.Content ?? throw new InvalidOperationException("The email attachment is not loaded.")),
                ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
                ContentTransferEncoding = ContentEncoding.Base64,
            });
        mime.Body = body.ToMessageBody();
        return mime;
    }
}
