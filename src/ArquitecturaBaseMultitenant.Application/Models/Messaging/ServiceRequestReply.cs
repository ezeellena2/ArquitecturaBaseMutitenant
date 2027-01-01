using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Único contenido de la cola. El destinatario y el texto se resuelven después de confirmar la entrada.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ServiceRequestReplyKey(Guid ChatId, Guid MessageId)
{
    public const string Channel = "whatsapp.service-reply";
    public override string ToString() => nameof(ServiceRequestReplyKey);
}

/// <summary>El vínculo que acredita el canal. Sin cuenta solo se puede orientar a verificar el teléfono.</summary>
public sealed record ServiceRequestContact(Guid ChannelId, Guid? UserId, Guid? MethodId, DateTime? VerifiedAtUtc)
{
    public override string ToString() => nameof(ServiceRequestContact);
}

/// <summary>Respuesta transitoria, sin teléfono, ligada a la entrada autorizada.</summary>
public sealed record ServiceRequestReply(ServiceRequestReplyKey Key, ServiceRequestContact Contact,
    string Text, IReadOnlyDictionary<string, string> Options, DateTime? ExpiresAtUtc)
{
    public override string ToString() => nameof(ServiceRequestReply);
}
