namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public enum WhatsAppNumberStatus { Connected, PaymentMissing, ReconnectRequired, Restricted, Disconnected }

/// <summary>De dónde salió el número: el arranque desde la configuración (solo Plataforma) o el alta embebida.</summary>
public enum WhatsAppChannelSource { Configuration, Signup }

public enum WhatsAppInbox { Customers, Internal }

public enum WhatsAppChatMessageKind { Text, Template, Note, Event, Media, Form, LocationRequest, Location }

/// <summary>El estado de un mensaje de formulario en la conversación: al salir (<c>Waiting</c>, <c>Answered</c>, <c>Unanswered</c>) y al recibir (<c>Saving</c>, <c>Saved</c>, <c>Rejected</c>, <c>Late</c>, <c>Unrecognized</c>) (E14, K1).</summary>
public enum WhatsAppMessageFormState { Waiting, Answered, Unanswered, Saving, Saved, Rejected, Late, Unrecognized, Receiving }

/// <summary>El resumen del último mensaje de formulario en la fila de la bandeja (E14, K1 y 240).</summary>
public enum WhatsAppConversationLastFormState { Sent, SendFailed, Unconfirmed, Saving, Saved, NotSaved, Unrecognized }

/// <summary>El tipo de cada valor de una tarjeta de respuesta en el chat, sin acoplar WhatsApp al módulo de Formularios (E14, §5).</summary>
public enum WhatsAppFormValueType { ShortText, LongText, Number, Date, YesNo, Choice, MultiChoice, Photo, Document, Calculation, Rows }

public enum WhatsAppMediaKind { Image, Audio, Video, Document, Sticker, Location, Other }

/// <summary><c>Uncertain</c> («Sin confirmar», ADR 0066) se deriva al leer, desde la cola: no se guarda.</summary>
public enum WhatsAppChatMessageStatus { Received, Pending, Sent, Delivered, Read, Failed, Uncertain }

public enum WhatsAppConsent { Accepted, Declined, NoAnswer, Unsubscribed }

public enum WhatsAppConsentSource { Bot, Import, Manual, Unsubscribe }

public enum WhatsAppTemplateCategory { Utility, Marketing, Authentication }

public enum WhatsAppTemplateStatus { Pending, Approved, Rejected, Paused }

public enum WhatsAppBroadcastStatus { Scheduled, Sending, Paused, Sent, Cancelled }

/// <summary>Calidad del número informada por Meta.</summary>
public enum WhatsAppQualityRating { Unknown, Green, Yellow, Red }

/// <summary>Motivo operativo por el que una difusión en curso quedó en pausa.</summary>
public enum WhatsAppBroadcastPauseReason
{
    ChannelReconnectRequired,
    ChannelPaymentMissing,
    ChannelRestricted,
    ChannelUnavailable,
    WindowExpired
}

/// <summary><c>Uncertain</c> («Sin confirmar», decisión 255) se deriva al leer, desde la cola: no cuenta como enviado ni como «No llegó».</summary>
public enum WhatsAppRecipientStatus { Pending, Sent, Delivered, Read, Replied, Unsubscribed, Failed, Uncertain, Queued }

public enum WhatsAppBotAction { Team, Reply, Support }

public enum WhatsAppAudienceKind { AllAccepting, Tag }

public enum WhatsAppPhoneImportOutcome { AlreadyMember, Invite, Invalid }
