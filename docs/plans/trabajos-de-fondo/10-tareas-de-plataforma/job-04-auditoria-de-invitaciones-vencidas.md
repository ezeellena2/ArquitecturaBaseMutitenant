# E10 · Job 4 · Auditoría de invitaciones vencidas

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · La migración a RabbitMQ está hecha desde el 26/12/2026 y el trabajo salió del calendario. Queda mostrarlo en el panel, parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión de producto.** Conservar «Venció la invitación» en la [auditoría de la organización](../../../features/organizaciones.md#auditoría). La validez del enlace se comprueba con `Invitation.CheckPending` al usarlo, aunque el aviso llegue tarde.

## Cómo funciona

1. **Emisión.** `InvitationIssuer` deja, en la misma transacción, un [aviso con fecha](../../../architecture/trabajos-de-fondo.md#avisos-con-fecha) para el minuto en que vence. Lleva la organización y la hora, sin destinatario ni secreto. Va redondeado al minuto que sigue: cargar miles de personas deja un aviso por minuto.
2. **Recepción.** `InvitationExpiryService` registra con `InvitationExpiryWriter` lo vencido de esa organización: 100 por aviso, y si queda más deja el siguiente en la misma transacción. Es el mismo camino que usa quien cierra una invitación vencida: comparte el bloqueo con aceptar, revocar y reenviar, y guarda la entrada del Sistema con la fecha real, las empresas y la marca `ExpiryRecordedAtUtc` en una sola transacción. Omite aceptadas, revocadas antes de vencer y duplicados. Vale en cualquier estado de la organización. Una que otro está cerrando se vuelve a mirar a los 30 segundos.
3. **Lo que emitió la versión anterior y lo que se pierda con la cola** se vuelve a dejar al arrancar, una hora después y al volver RabbitMQ, solo en las organizaciones con alguna sin registrar.
4. **Relación con el job 5.** La limpieza diaria `invitations.retention` sigue aparte, según la [ADR 0062](../../../decisions/0062-retencion-de-los-datos-del-ingreso.md). Una invitación vencida queda protegida hasta registrar su vencimiento. La marca por sí sola nunca autoriza borrar. Tampoco se purga la de quien tiene datos cargados en Formularios, y su vencimiento se registra igual.
5. **Empresas de la entrada.** La auditoría guarda las empresas que la persona tiene al registrar el vencimiento. Si cambian después de vencer y antes de registrarlo, quedan las nuevas. El aviso achica ese intervalo de una hora a un minuto.

Lo prueban `OrganizationAuditTests` con RabbitMQ de verdad, `InvitationExpiryServiceTests`, `InvitationRetentionTests` y `ScheduledJobRetentionDiscoveryTests`.
