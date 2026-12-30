namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Identidad sellada de un aviso reservado por el outbox. No transporta contenido ni permisos.</summary>
internal sealed record ServiceNoticeTarget(Guid TenantId, Guid UserId, Guid PeriodId, Guid RequestId, Guid Episode, Guid MessageId);

/// <summary>Vínculo verificado al autorizar la salida. No lleva el teléfono ni se guarda en la reserva.</summary>
internal sealed record ServiceNoticeRecipient(Guid UserId, Guid MethodId);

/// <summary>Solo los datos permitidos para el aviso y los hechos que cubre en esa reserva.</summary>
internal sealed record ServiceNotice(ServiceNoticeTarget Target, string Organization, string Path, IReadOnlyList<Guid> FactIds,
    ServiceNoticeRecipient? VerifiedRecipient);
