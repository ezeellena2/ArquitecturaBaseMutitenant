# E10 · Administración de tareas programadas desde Plataforma

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Decisión 319. Inventario estático revisado. El dueño aprobó el alcance de JP1, la retención configurable del Outbox y la migración de bajas a RabbitMQ. Sin autorización de implementación ni despliegue. [Hoja de ruta](../../plan-de-desarrollo.md) · [Plan de E10](../../despliegue/10-despliegue/plan.md#b13--gestionar-tareas-de-plataforma-319).

**Spec:** [Traspaso 22, decisión 319](../../traspasos/22/spec.md) · [Contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) · [Calendario verificado](../10-mensajeria/plan.md).

## Forma de trabajo

JP0–JP7 desglosan la misma entrega de E10. La implementación local espera H01 → K1 y el cotejo de JP1 con los tableros. No necesita Azure. Tras JP2, B13 y F8 trabajan en paralelo con el mismo contrato. B6 prueba la compatibilidad de versiones. I1 comprueba el resultado en destino una sola vez con el resto de E10.

| Paso | Espera | Salida comprobable | Esfuerzo estimado |
|---|---|---|---|
| JP0 · Inventario | T22 y J3 | Hecho para los 20 trabajos del [catálogo actual](../../../architecture/trabajos-de-fondo.md#3-trabajos-por-reloj). Cotejar altas y bajas al comenzar. | Revisión estática |
| JP1 · Producto | JP0 | Matriz aprobada por ID, modos, horarios y efectos. Confirmar diferencias con los tableros. | ½–1 día |
| JP2 · Contrato | JP1 y K1 | Aceptación de datos, rutas, permisos, traducciones, ejemplos y dobles. | 1–2 días |
| JP3 · B13 | JP2 | Política aplicada por evento y recuperada al arrancar. | 2–3 días |
| JP4 · B13 | JP3 | Un solo efecto, resultado consultable y auditoría. Corregir la retención del Outbox, migrar bajas y retenciones a RabbitMQ, evaluar la auditoría diferida de invitaciones y depurar el historial del transporte. | 2–4 días para el primer caso configurable |
| JP5 · F8 | JP2 | Lista, edición, historial y confirmación en paralelo a JP3–JP4. | 2–4 días |
| JP6 · Pruebas | JP4 y JP5 | Verificar fallos, aislamiento y costo local con dos réplicas. | 1–2 días |
| JP7 · B5 y F4 | JP6 | Dejar manual, QA y recorrido listos para el cierre de E10. | ½–1 día |

Estimaciones en jornadas de trabajo para un primer caso configurable, con dobles y sin rediseño. No incluyen esperas de Producto, infraestructura ni validaciones externas. JP7 deja la parte local lista. El hito 319 requiere además CONTINUIDAD por B6. No es requisito para reabrir la cola de Jira.

## Qué verificar al arrancar

Contrastar `ScheduledJobRegistration`, los registros `AddScheduledJob<T>` y la ficha técnica. El catálogo varía por instalación. No restaurar el barrido `platform.background-safety-net`. Distinguir tareas de reloj de los consumidores de RabbitMQ. Mantener Hangfire, el panel técnico de lectura y los horarios de cada organización en su módulo.

**Decisión JP1.** El operador puede pausar, reprogramar o ejecutar a mano con confirmación las limpiezas de los jobs 7 a 10 y 14. Separar los avisos de credenciales por vencer de la limpieza de comentarios del job 10. La programación de los avisos pasará al Centro de avisos y comunicaciones. Listar las tareas protegidas instaladas en solo lectura con el motivo de la restricción. El plazo de conservación del Outbox se edita por separado en Configuración de Plataforma. Cambiarlo no otorga control sobre la ejecución de la limpieza.

**Diferencias para JP2.** Hoy ninguna tarea está marcada como configurable, el aviso y la purga comparten trabajo y falta la limpieza del historial de RabbitMQ. Omitir tareas ficticias del tablero.

### Horarios desde Plataforma

En cada tarea programada mostrar la última ejecución con su resultado, el horario vigente, la zona horaria y la próxima ejecución en esa zona. Si es de solo lectura, explicar el motivo. En cada tarea configurable permitir editar por separado frecuencia, días, hora y zona. La frecuencia diaria de las limpiezas es el valor inicial. Ofrecer ejecución diaria o semanal en uno o varios días elegidos y los intervalos adicionales habilitados para la tarea. Por ejemplo, programar una limpieza los lunes y jueves a las 03:00 de Buenos Aires.

Antes de guardar, mostrar cuándo correría con el cambio. Al confirmar, mostrar la próxima ejecución calculada por el servidor. En modo manual o apagado indicar que no hay próxima ejecución automática. «Ejecutar ahora» requiere permiso y confirmación aparte y conserva el horario. En los avisos por evento, indicar qué los dispara y dónde se modifica el plazo cuando corresponda. Un evento de RabbitMQ no tiene una frecuencia de Hangfire.

### Criterio para revisar los demás jobs

Revisar cada responsabilidad por separado según [trabajos de fondo](../../../rules/trabajos-de-fondo.md). Registrar qué la origina, cuándo debe ocurrir, qué la invalida y cómo se recupera. Aplicar el criterio al analizar cada job, sin autorizar retiros en bloque.

| Cuándo hay trabajo | Mecanismo | Ejemplo |
|---|---|---|
| Un cambio exige actuar ahora | Encolar en la transacción y entregar por RabbitMQ al confirmar. | Despertar el envío de los mensajes del Outbox. |
| Un evento fija un vencimiento individual o un reintento | Encolar un mensaje diferido con identidad y fecha en la misma transacción. Revalidar al recibir. | Ejecutar una baja al terminar su gracia. |
| El calendario exige mantenimiento por lotes o una conciliación periódica indispensable | Mantener Hangfire con exclusión entre réplicas y justificar la frecuencia. | Limpiar diariamente los envíos terminados según la retención vigente. |

Si un job mezcla responsabilidades, separar las que pueden dispararse por evento. Una entrega diferida programa una ocurrencia. Encadenar mensajes para recrear un calendario obliga a resolver la próxima ejecución, las omisiones y la recuperación. Conservar el calendario común. Antes de sustituir un barrido, demostrar equivalencia, reentrega sin efectos duplicados, reversión y ausencia de consultas periódicas para descubrir pendientes.

| Grupo | Condiciones de operación |
|---|---|
| Bajas, retenciones obligatorias, aplicación de cuotas, protección contra duplicados, invitaciones, marcas de lectura y borrado de archivos liberados | Mantener garantías y medir demoras. Evitar controles que anulen obligaciones. |
| Limpiezas de contadores (job 7), claves de idempotencia (job 8), cargas sin confirmar (job 9), comentarios de integraciones (job 10) y sesiones de formularios de WhatsApp (job 14) | Tras separar las responsabilidades, permitir cambiar el horario, desactivar sin plazo, reactivar o ejecutar a mano con confirmación según el modo y los permisos de cada tarea. |
| Historial de RabbitMQ (pendiente de implementar) | Mantenimiento protegido por destino. Definir plazo y frecuencia con JP1. Reutilizar el calendario de retención si permite los mismos límites y permisos. |
| WhatsApp, avisos de presupuesto y vencimientos de integraciones | Separar el efecto opcional de las garantías técnicas. No saltear la autorización de una organización, el cupo, el horario o la deduplicación del envío. |
| Módulo ausente, ID desconocido o tarea nueva | Omitir del listado configurable y rechazar ejecución. Incorporar solo con política explícita y prueba. |

## Contrato · JP2

Completar los cuatro endpoints de [K1](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) bajo `/api/platform/scheduled-jobs`. Reutilizar el patrón de `Api/Controllers/Platform/PlatformSettingsController.cs`, `Application/Services/Platform/PlatformSettingsService.cs` y `Domain/Authorization/PlatformPermissions.cs`. Proponer `PlatformScheduledJobsController`, contratos HTTP, modelos y `IPlatformScheduledJobsService`. No aceptar tipo de clase, destino libre, cron ni parámetros arbitrarios.

| Operación | Permiso individual de Plataforma | Entrada y resultado previstos | Prueba |
|---|---|---|---|
| GET listado | Consultar | Devolver ID estable, nombre, módulo, alcance, modos y acciones admitidas, frecuencias permitidas, horario efectivo, zona, última ejecución con resultado y próxima ejecución UTC si existe. Catálogo acotado por instalación. | Sin datos de clientes, sin módulo retirado ni consultas por fila. |
| GET detalle | Consultar | Sumar descripción, impacto, revisión, horario y página de ejecuciones con identificador, origen, solicitante autorizado, fechas, estado y resultado seguro. Cursor por fecha e ID, límite validado y filtro opcional por ejecución. | Dos resultados en el mismo instante, recuperación por ID sin barrer páginas. |
| PUT política | Administrar | Modo, frecuencia, días de semana o intervalo según corresponda, hora civil, zona, revisión y motivo. Devolver política efectiva, próxima ejecución UTC si existe y nueva revisión. | Guardar no ejecuta. Rechazar una semana sin días y valores incompatibles. Ante 409 conservar borrador y releer. |
| POST ejecución | Ejecutar | Confirmación, revisión, motivo e `Idempotency-Key`. Devolver 202 con ID y estado de la solicitud aceptada o recuperar la existente. | Reintento, vencimiento coincidente y doble clic dejan un efecto. Una tarea desactivada rechaza el pedido. |

Acceso exclusivo de operador, sin heredar poderes entre permisos. Validar la política y la autorización en el servidor. Prever 400 por entrada inválida, 401/403 por acceso, 404 por ID no disponible y 409 por estado o revisión incompatibles. Usar ProblemDetails y códigos de área como `Platform.ScheduledJob.RevisionConflict`. Recursos es/en y mensajes de conflicto, ejecución pendiente, parcial e incierta. Probar con cuentas B2B, B2C, sin permiso y permiso revocado.

**Almacenamiento.** Proponer en `platform` una política por ID estable con versión y una tabla de ejecuciones con índice por tarea, fecha e ID. Relacionar por ID lógico aunque falte la política o se retire el módulo. Reservar una ocurrencia única por tarea y destino, distinguiendo el intento de su efecto. Conservar el recibo del efecto en el destino de H01. Reutilizar idempotencia, auditoría, retención y outbox. No almacenar cuerpos de mensajes, secretos ni datos de otras organizaciones en el historial. Migración aditiva con dos versiones y prueba de snapshot. Aplicar el plazo del proyecto sin agregar otro reloj de purga.

## Back · B13

- **JP3.** En `Infrastructure/Scheduling` extender el catálogo, `ScheduledJobCatalogSync` y la integración con `ScheduledJobLocks`. Incorporar política de dominio, configuración EF, repositorio, servicio y consumidor de cambio de política. Guardar revisión, motivo, auditoría y evento en la unidad de trabajo. Tomar como referencia `ScheduledJobRegistration.cs` y [trabajos de fondo](../../../rules/trabajos-de-fondo.md). Sin política se conserva el cron original. Reconciliar al inicio y por señal. Ignorar revisiones viejas. Un reinicio no restaura valores descartados. Probar con cambio de zona, hora repetida e inexistente, dos ediciones y evento duplicado.
- **JP4.** Extender `ScheduledJobDispatcher` con aceptación durable e historial, conservando `TenantJobRunner` y la reserva por destino. Agregar lector paginado y pruebas de integración de ejecución. Resolver la coincidencia antes del efecto bajo una reserva corta. Una pausa descarta turnos viejos y respeta los ya aceptados. Distinguir omisión, avance, éxito, parcial, fallo y resultado incierto. Conciliar antes de repetir un efecto externo. Un resultado parcial no debe aparecer exitoso porque el método retornó sin excepción. Probar fallos de un destino sin bloquear los demás.

### JP4 · Job 1 · Retención del Outbox

**Decisión aprobada.** Plataforma configura de 7 a 90 días enteros, inicialmente 30. Mantener `messaging.outbox-retention` diario a las 03:30 UTC, sin pausa, desactivación, cambio de horario ni purga manual. Guardar nunca ejecuta la limpieza.

**JP2 y B13.** Guardar `outboxRetentionDays` en `platform.PlatformSettings`. En la próxima limpieza aplicar el plazo vigente a todos los envíos terminados, incluidos los existentes. Contar desde el cierre original. Reducir puede adelantar borrados y ampliar protege lo aún conservado, sin recuperar lo eliminado. Son independientes la vigencia de envío, la gracia de baja y el historial del transporte.

1. **Cierre.** `COALESCE(SentAtUtc, CreatedAtUtc)` acorta el plazo de inciertos tardíos. Registrar en `OutboxMessage` y escrituras SQL la transición UTC a `Sent`, `Cancelled`, `Uncertain` o `Failed` definitivo, incluso por vencimiento o interrupción. Nunca reenviar automáticamente un incierto.
2. **Históricos.** Migración aditiva. Recuperar `SentAtUtc` u otra evidencia fiable. En su ausencia contar desde la primera observación terminal, sin presentarla como fecha real. Cubrir escrituras anteriores y habilitar edición cuando ambas versiones respeten la política.
3. **Elegibilidad.** Compartir entre simulación, selección, orden y bloqueo en `OutboxRetentionRepository` el corte estricto de `OutboxRetentionService` (cierre anterior al instante de evaluación UTC menos el plazo). Revisar índice y proyección `SentOrCreatedAtUtc`. Excluir pendientes, reintentos, reservas, referencias de `LoginInvitations` e invitaciones de operador protegidas. Exigir consolidación en módulos y Plataforma antes de borrar. Si queda pendiente o falla, conservar las filas afectadas y continuar con las demás.
4. **Borrado.** Lotes acotados con `SKIP LOCKED`. Revalidar elegibilidad en `platform.purge_outbox_messages` y recalcular el corte si cambió la política antes del borrado. Ante fecha o política insegura conservar la fila.
5. **JP6 y B6.** En `PlatformSettingsTests`, `OutboxRetentionTests` y `WhatsAppOutboxRetentionTests` comparar simulación y función SQL con reloj controlado. Cubrir límites, cierres tardíos, históricos, invitaciones, reservas, fallo de consolidación, ampliación concurrente y dos réplicas y versiones sin reenvíos.

### JP4 · Job 2 · Bajas y retenciones por RabbitMQ

**Migración aprobada, pendiente.** Sustituir ambas consultas horarias de `identity.account-deletion` (`ClaimNextAsync` y `ListExpiredRetentionsAsync`) por eventos diferidos. Mantener el job protegido hasta demostrar equivalencia.

**Producto aprobado.** Configurar desde Plataforma la gracia de 7 a 90 días (30 iniciales) y hasta cinco recordatorios para bajas nuevas. Aplicar el [contrato de avisos, canales, simulador y pruebas](../../despliegue/10-contrato/plan.md#bajas-de-cuenta-y-simulador). Conservar fechas y avisos ya acordados y retenciones de cada módulo. Tras cancelar, una nueva solicitud toma la política vigente.

**JP2 · Contratos internos.** Registrar consumidores y rutas por destino según [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md). Al aceptar, programar cierre y recordatorios por separado con `IMessageQueue.SendAsync` en la misma transacción. Una reversión descarta todo. Al confirmar, `DispatchMessageQueue` deja el contenido en PostgreSQL y `DispatchWire` publica referencias con `x-opt-delivery-time` en colas quorum compartidas de [RabbitMQ 4.4](https://www.rabbitmq.com/docs/quorum-queues#delayed-messages). Entrega por suscripción desde la fecha UTC, sin sondeo.

**Avisos.** Reutilizar `AccountDeletionNotifier` y `AccountNoticeIssuer`. Al entregar, revalidar solicitud, revisión, fecha, estado, canal y destinatario. Descartar recordatorios de bajas canceladas, sustituidas, vencidas o completadas. Deduplicar por solicitud, aviso y destino. Independizar el cierre de la entrega. Coordinar con el [Centro de avisos](../../notificaciones/plan-maestro.md) sin depender de etapas posteriores.

| Origen | Qué programar | Qué validar al recibir |
|---|---|---|
| `AccountDeletionScheduler`, común a la persona y a Plataforma | Guardar una identidad única por solicitud y encolar la baja global para `DeletionScheduledForUtc`. Conservar autorización, bloqueos, gracia, revocaciones y avisos vigentes. La cancelación invalida esa identidad y una nueva solicitud recibe otra. | Reclamar bajo bloqueo solo esa cuenta y solicitud. Verificar identidad, fecha vigente ya alcanzada y estado `PendingDeletion` o `Suspended` con baja programada. Descartar entregas canceladas, sustituidas o ya completadas, incluso si coincide la fecha. Diferir de nuevo una entrega anticipada vigente. |
| `EngagementDeletionParticipant`, al crear cada fila de `ConsumerDataRetentions` | Encolar por ID de retención y organización personal para su propio `RetainUntilUtc`. Respetar la fecha persistida aunque cambie la política o ya se haya cerrado la cuenta. | En el alcance personal, bloquear y verificar ID, organización, vencimiento y `CopyReplacedAtUtc` nulo. Mantener en una transacción el reemplazo de la copia y su marca. Ante una entrega anticipada conservar el vencimiento. |

**Continuidad.** Mantener en `AccountDeletionProcessingService` el reclamo, una transacción por organización con `ITenantScope` y el cierre global separado tras completar todas. Revalidar solicitud, vencimiento y reserva en cada paso. Registrar el avance por solicitud y organización junto con sus efectos. Ante un corte, retomar lo pendiente sin repetir limpieza, retenciones, avisos ni cierre. Si hay contención o una reserva vigente, asegurar la reentrega antes de confirmar el mensaje. Al vencer la reserva, permitir un nuevo reclamo y rechazar al titular anterior. Acotar reintentos y dejar los agotados en revisión.

**Retenciones en disputa.** Hoy `ConsumerDataRetentionRepository` usa `SKIP LOCKED` y el servicio devuelve éxito si no obtuvo fila. Distinguir una fila ocupada de una ya procesada. Si la transacción que tiene el bloqueo revierte, otra entrega debe completar el reemplazo sin depender del barrido.

**Lotes.** `AccountDeletionOptions.BatchSize` admite 1–10.000 (100 iniciales), pero `ConsumerDataRetentionReader` rechaza más de 100. Paginar por vencimiento e ID en bloques de hasta 100 respetando el presupuesto. Probar 100, 101 y 10.000 sin omisiones incluso al revertir.

**Corte y reversión (B6).** Habilitar primero lectores compatibles y comprobar rutas. Migrar por lotes reanudables las solicitudes y retenciones abiertas, futuras y vencidas, respetando reservas y deduplicando por identidad. Conciliar las altas de copias antiguas antes del corte. Probar el relevo con un único responsable por efecto. Para revertir, pausar consumidores, conciliar entregas en curso y restablecer el barrido compatible desde el estado persistido. Conservar contratos y pendientes para reanudar.

**Aceptación (JP6, B6 e I1).** Ampliar `AccountDeletionProcessingTests`, `PlatformAccountDeletionTests` y `AccountDeletionSharedTests`.

- Con dos réplicas, probar ambos orígenes, cancelación y nueva solicitud, duplicados, caída entre organizaciones y antes del cierre, reserva vencida y retenciones con distintas fechas y bloqueos concurrentes.
- Probar entrega diferida con 30 días, plazos configurados menores y mayores, cambio de configuración entre solicitudes y distintos vencimientos de retención. Simular reinicio, desconexión antes de confirmar y pérdida del broker con entregas confirmadas. Inventariar y conciliar por contrato antes de reponer solo faltantes, sin adelantar fechas.
- Comparar efectos y pendientes con el job horario y medir en reposo con el job deshabilitado en la prueba. Exigir cero consultas periódicas para descubrir bajas o retenciones. Solo entonces retirar el cron y actualizar el catálogo.

### JP4 · Job 4 · Auditoría de invitaciones vencidas

**Decisión de producto.** Conservar «Venció la invitación» en la [auditoría de la organización](../../../features/organizaciones.md#auditoría). Sustituir el barrido horario de `invitations.expiry` por entrega diferida solo si se puede reutilizar el transporte actual sin perder registros ni introducir otro calendario. La validez del enlace se sigue comprobando con `Invitation.CheckPending` al usarlo, aunque el aviso llegue tarde.

1. **Emisión.** Registrar el contrato y su ruta en `work`. Al emitir o reenviar en `InvitationIssuer`, guardar en la misma transacción el aviso para `ExpiresAtUtc` con organización, ID de la invitación y fecha, sin destinatario ni secreto. Reutilizar RabbitMQ 4.4 y el publicador de JP4. Un reenvío genera una invitación distinta.
2. **Recepción.** Releer la invitación en su organización bajo el bloqueo compartido con el job anterior. Revalidar la fecha y aplicar `RecordExpiry`. Si venció pendiente, incluso si la revocaron o reenviaron después, guardar la entrada del Sistema con la fecha real y la marca `ExpiryRecordedAtUtc` en una sola transacción. Omitir aceptadas, revocadas antes de vencer y duplicados. Recuperar lo pendiente al reactivar una organización suspendida. Mantener las restricciones de las cerradas.
3. **Relación con el job 5.** Mantener independiente la limpieza diaria `invitations.retention`. Una revocada al vencer o después queda protegida hasta registrar su vencimiento. La marca por sí sola nunca autoriza borrar. Respetar plazo, estado cerrado y existencia de una invitación posterior para el mismo miembro y destino. Una fila protegida no bloquea las demás.
4. **Prueba y corte.** Ampliar `OrganizationAuditTests`, `ScheduledJobRetentionDiscoveryTests` e `InvitationRetentionTests`. Probar dos versiones y réplicas, límite de fecha, reenvío antes y después, reactivación, pérdida del broker y reversión. Verificar una sola entrada antes y después de purgar y su consulta por el Asistente mediante `org_audit` con `audit.read` y aislamiento entre organizaciones. Incluir invitaciones previas al corte. Comparar el costo con muchas aceptaciones y vencimientos simultáneos. Retirar el cron solo tras demostrar equivalencia y cero sondeos de vencimientos en reposo.

### JP4 · Job 6 · Lecturas de la campana

Pasar `notifications.read-cleanup` de cada hora a **una vez al día** en Hangfire. Mantener la ejecución protegida y la exclusión entre réplicas. La [campana actual](../../../features/notificaciones.md) ya guarda qué aviso abrió cada cuenta. Limpiar solo las marcas de más de 90 días desde la lectura. El hecho de origen queda intacto. Si sigue visible, el aviso puede volver a figurar como pendiente de lectura.

Verificar el calendario en `BackgroundCatalogTests` y la retención por cuenta en `NotificationsTests`. Comprobar que los 20 lotes de 1.000 alcanzan para el volumen diario y medir cómo se recupera una ejecución omitida. Con capacidad suficiente, una marca que cumple el plazo justo después de la limpieza espera hasta el día siguiente.

### JP4 · Job 7 · Limpieza de contadores vencidos

Cambiar el horario base de `RateLimitCounterCleanupJob` de cada hora a **una vez al día** en Hangfire. Incluir `rate-limit.counter-cleanup` en el panel según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Al desactivarlo, advertir que se acumularán contadores vencidos en PostgreSQL y permitir guardar. Mantener la decisión hasta que el operador la cambie, incluso tras reinicios y relevos. Las cuotas siguen vigentes y cada período nuevo usa su propio contador.

Probar en JP5 y JP6 que, terminada cualquier ejecución ya aceptada, el modo desactivado evita tanto el borrado global como la consulta de organizaciones con vencidos. Al reactivar, respetar el próximo horario sin repetir turnos omitidos. Con `DistributedRateLimitTests` y `WindowQuotaCounterIntegrationTests`, verificar que se purgan solo períodos vencidos, incluso tras una caída de Redis. Medir si los 50 lotes de 1.000 globales y otros tantos por organización alcanzan para el volumen diario y el atraso tras una pausa.

### JP4 · Job 8 · Limpieza de claves de idempotencia

Pasar `IdempotencyCleanupJob` de cada hora a **una vez al día** en Hangfire. Permitir apagar y reactivar `idempotency.cleanup` desde Plataforma según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Mantener la validez de las claves comunes y la retención de los vínculos durables, por defecto 24 horas y 30 días respectivamente. Antes de apagar, advertir que se acumulan respuestas y registros técnicos y que los vínculos durables pueden seguir reconociendo pedidos antiguos hasta la purga. Permitir guardar la decisión sin plazo.

En JP5 y JP6 probar que apagar solo la limpieza conserva la protección ante reintentos y que la pausa persiste tras un reinicio. Una vez finalizado lo ya aceptado, verificar cero consultas de este job mientras esté apagado. Al reactivar, respetar el próximo horario y medir el atraso. Ampliar `IdempotencyCleanupTests` y `DurableIdempotencyTests` para comprobar que se eliminan solo registros vencidos, se omiten filas bloqueadas y se conservan los efectos originales de cada organización y de Plataforma.

### JP4 · Job 9 · Archivos

Separar la conciliación del almacenamiento de la recuperación de borrados. Hasta completar el corte, mantener el job mixto protegido. Reutilizar el transporte de [RabbitMQ](../../../architecture/rabbitmq.md) y el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma).

1. **J9.1 · Reintentos.** Mantener la liberación y el evento en la misma transacción. Extender los reintentos de `DeleteStoredFiles` en `StoredFileQueuedMessageContributor` con esperas prolongadas. Reutilizar el mismo evento y la entrega diferida confirmada antes del acuse anterior. Comparar con las oportunidades actuales, incluidos los ciclos rápidos de cada rescate. Evitar un calendario propio y consultas periódicas para descubrir borrados.
2. **J9.2 · Recuperación individual.** En `StoredFileCleanupService` verificar por dueño qué miembros del lote siguen liberados. Conservar el progreso de los demás si falla o se demora un original o su miniatura. Probar 100 archivos con fallos parciales, cancelación y caída antes de confirmar. Al agotar los intentos, identificar los pendientes en el historial y la cola de fallidos para revisión manual.
3. **J9.3 · Transición.** Inventariar y resolver una sola vez los pendientes sin evento y las revisiones fallidas. Conservar intentos, fechas e historial. Ampliar `DispatchCutoverTests` y `StoredFileLifecycleTests` con dos organizaciones, dos réplicas, dos versiones, reentrega, relevo, pérdida del broker y reversión. Exigir cero archivos activos eliminados y ningún pendiente sin recuperación o revisión.
4. **J9.4 · Limpieza diaria.** Tras verificar equivalencia, retirar `RequeueReleasedAsync` y sus consultas. Retirar columnas y funciones exclusivas cuando ya no las usen la ruta ni las versiones compatibles. Conservar el ID `files.safety-net` para la conciliación configurable en Hangfire **una vez al día**. Revisar el diario de cargas sin confirmar de más de 24 horas. Confirmar las referenciadas y borrar solo las huérfanas. Al apagarla desde Plataforma, advertir que pueden quedar archivos ocupando espacio. Probar que los borrados de RabbitMQ siguen funcionando con la tarea apagada y que, sin candidatos, el job no consulta PostgreSQL.

### JP4 · Job 10 · Integraciones

Separar las responsabilidades de `IntegrationCredentialExpiryJob`. Hasta que todas las copias distingan ambos trabajos, mantener protegido el job mixto. Evitar que dos versiones programen la misma limpieza o dupliquen el aviso.

1. **E10 · Comentarios.** Mantener `IntegrationFeedbackRetentionService` en Hangfire **una vez al día**. Conservar el horario inicial de las 03:30 UTC y el plazo independiente `IntegrationFeedbackRetentionDays` de Plataforma (90 días iniciales). Permitir cambiar el horario, apagar sin plazo y reactivar desde el [panel de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Advertir que se conservarán comentarios antiguos. La pausa solo afecta la limpieza.
2. **Centro de avisos · Credenciales.** Conservar el aviso actual hasta el relevo por el [Centro de avisos y comunicaciones](../../notificaciones/plan-maestro.md#preparación-y-dependencias-reales). Al crear o rotar una credencial, registrar en la misma transacción el aviso diferido por RabbitMQ. Calcular la fecha según la anticipación editable en Plataforma (7 días iniciales). Incluir las credenciales existentes al migrar y reprogramar por evento al cambiar el plazo. Si ya entró en la ventana y sigue vigente, evaluar el aviso de inmediato. Encolar solo referencias, sin secretos.
3. **Entrega y corte.** Revalidar organización, módulo, vigencia, revocación, fecha actual de vencimiento, política y permisos de los destinatarios. Descartar entregas obsoletas y deduplicar por organización, credencial y vencimiento, incluida la marca de aviso previa. Preservar el control de acceso al usar la credencial y una única entrada en la campana. Retirar el barrido de avisos al comprobar el relevo, sin otro calendario intermedio.
4. **JP6 y Centro.** Ampliar `IntegrationFeedbackTests` e `IntegrationCredentialExpiryJobTests`. Probar pausa y reactivación de la limpieza, conservación por organización, rotación, revocación, cambio de anticipación, reentrega, dos réplicas y reversión. Verificar que apagar la limpieza no impide avisar ni prolonga la validez de una credencial.

### JP4 · Job 11 · Chats esperando

Retirar el barrido de `whatsapp.waiting-notice` cada 15 minutos. Resolver los avisos y su recuperación con RabbitMQ en E10, sin esperar al Centro de avisos. Mantener el plazo o «No avisar» en cada equipo. Una vez retirado, excluir el job del panel de Hangfire.

1. **Disparo y recuperación.** Reutilizar `WhatsAppWaitingNoticeTriggerIssuer` y `CheckWhatsAppWaitingNotices` al entrar o salir de la espera, cambiar de equipo o plazo y reactivar el módulo. Adaptar el contrato en `WhatsAppQueuedMessageContributor` para recuperar una ejecución interrumpida y reintentar por entrega diferida. Al agotar intentos, dejar el fallo visible para revisión. Evitar sondeos y cadenas de reintentos sin límite.
2. **Un solo aviso.** En `WhatsAppWaitingNoticeService`, bajo el bloqueo del ámbito, revalidar módulo, equipo, plazo y chats sin tomar. Guardar la marca y los correos en el Outbox en la misma transacción. Garantizar un correo por integrante activo y período continuo de espera del equipo. Descartar avisos obsoletos y reconocer un período nuevo aunque la bandeja se vacíe y vuelva a llenarse antes de consumir la señal anterior. Conciliar una entrega de correo incierta antes de reenviar.
3. **Prueba y corte.** Ampliar `WhatsAppWaitingNoticeTests` y `WhatsAppMinuteJobsDiscoveryTests`. Probar atención antes del plazo, cambio de equipo, desactivación y reactivación, eventos invertidos, dos organizaciones y Plataforma, dos réplicas, caída antes y después del commit, reentrega y agotamiento. Conciliar una vez las esperas y marcas previas. Con dos versiones compatibles, comprobar reversión, cero correos duplicados y cero consultas periódicas en reposo. Retirar registro, cron persistido, job, consulta de descubrimiento y función SQL en orden compatible. Conservar el consumidor y la deduplicación del correo.

### JP4 · Job 12 · Difusiones de WhatsApp

Retirar el barrido de `whatsapp.broadcast` siguiendo [J12.1–J12.6](../10-mensajeria/plan.md#job-12--difusiones-de-whatsapp). Mantenerlo protegido hasta demostrar recuperación por RabbitMQ sin perder destinatarios ni repetir envíos. Después del corte quitarlo del catálogo de Hangfire. La programación, el vencimiento y la reprogramación de cada campaña siguen en Difusiones.

### JP4 · Job 13 · Retiro de formularios en WhatsApp

Retirar el barrido de `whatsapp.flow-deprecation` según [J13.1–J13.5](../10-mensajeria/plan.md#job-13--retiro-de-formularios-en-whatsapp). Mantenerlo protegido hasta probar la recuperación por RabbitMQ. Antes del corte verificar que ni el retiro en Meta ni la limpieza de sesiones (`whatsapp.flow-session-cleanup`) perjudiquen respuestas recibidas a tiempo. La limpieza conserva su calendario independiente.

### JP4 · Job 14 · Limpieza de sesiones de formularios de WhatsApp

**Decisión aprobada, pendiente de implementación.** Mantener `whatsapp.flow-session-cleanup` en Hangfire. Pasar de cada hora a una vez al día por defecto. En Plataforma permitir cambiar frecuencia, días, hora y zona, previsualizar la próxima ejecución, ejecutar a mano con confirmación, desactivar y reactivar. Advertir que al espaciar o apagar la tarea se conservan datos sensibles por más tiempo. La pausa solo afecta al lote. Mantener la limpieza inmediata al cerrar cada respuesta y las obligaciones de privacidad.

En `WhatsAppFlowSessionCleanupJob` conservar lotes de 100, exclusión entre réplicas y alcance por organización, incluidas las suspendidas o cerradas. Borrar solo las opciones y ubicaciones temporales cuando sea seguro. Conservar la sesión y el registro de Formularios. Aplicar la [protección de respuestas del job 13](#jp4--job-13--retiro-de-formularios-en-whatsapp) en la selección y antes de borrar bajo bloqueo. Ni la falta de vínculo con la sesión ni un día adicional bastan para descartar una respuesta a tiempo aún en cola, en captura, con archivos o reintentos. Resolver el ingreso simultáneo sin sondeos ni consultas por sesión.

Probar en `BackgroundCatalogTests` y `WhatsAppFlowSessionRetentionTests` el calendario, pausa, ejecución manual, reactivación con acumulación y dos réplicas. Intercalar una limpieza entre recepción y captura, incluso tras 24 horas, con catálogo, ubicación y adjuntos. Exigir una única respuesta registrada y limpieza posterior sin afectar otras organizaciones. Medir capacidad diaria y demora hasta liberar datos.

### JP4 · Retención del transporte

La limpieza diaria del job 1 alcanza a `platform.OutboxMessages`. Planificar por separado en B13 la de `dispatch.dispatch_events` y `dispatch.dispatch_effects`, preservando también las entregas pendientes del job 2. Los 20 trabajos de JP0 son el inventario instalado. Esta operación todavía no corre.

1. **JP1–JP2.** Medir crecimiento por destino e índices. Aprobar plazo, lote y frecuencia antes de borrar. Contar desde el cierre del efecto y cubrir reentregas, fallidos, restauraciones, convivencia de versiones y deduplicación. Sin un límite seguro, conservar la clave y el historial necesario. Simular primero y contar candidatos y exclusiones por motivo.
2. **Elegibilidad.** Exigir publicación confirmada, efecto `done` conciliado y ausencia de referencias vigentes para el origen, organización, clave y revisión. Excluir pendientes, diferidos, reservas, cuarentena, fallidos, revisión y resultados externos inciertos. Conservar las revisiones que impiden repetir un efecto. Verificar cada lote de archivos, sus miembros en `dispatch.file_members` y la vista `dispatch.file_history`. Conservar el historial de archivos aún liberados y de todo lote con un miembro pendiente.
3. **Ejecución.** Usar Hangfire y la exclusión existente por tarea y destino. Dar permisos mínimos al mantenimiento. Recorrer por índice en lotes acotados y transacciones breves. Bloquear y revalidar cada conjunto antes de eliminar miembros elegibles, eventos y efectos sin referencias. Omitir filas ocupadas. Si falla, revertir el lote, registrar avance y causa sin contenido sensible y continuar en la próxima ejecución. Evitar sondeos de pendientes.
4. **Aceptación de JP6 e I1.** Probar dos copias, dos organizaciones, un lote parcial de archivos, una reentrega tardía y una caída entre borrados. Verificar reversión, reanudación, idempotencia y restauración sin nuevos envíos ni cobros. Comparar filas, espacio, duración, bloqueos y plan SQL con volumen representativo. Ante inconsistencias suspender la purga y alertar.

**Texto para el chat de contrato y back**

> Verificá JP1, H01 y K1. Leé la spec 319 y el contrato. Cerrá JP2 con ejemplos de respuesta y conflictos para F8. Tras la habilitación, implementá JP3 y después JP4 por B13, incluida la retención del transporte. Usá el catálogo, los bloqueos y el outbox existentes. Probá cada tarea con test dirigido y build. Señalá al revisor los cambios de permisos, datos, efectos y aislamiento. No modifiques el front ni uses proveedores reales.

## Front · F8

**JP5 · Bajas.** En Configuración editar gracia y recordatorios, mostrar avisos protegidos y simular el borrador sin efectos. En Mi cuenta y Cuentas de Plataforma mostrar plazo y fecha confirmada. Sustituir los 30 días literales de `platformAccounts.json` en es/en. Probar cambios con el diálogo abierto y bajas previas.

**JP5 · Outbox.** En «Privacidad y retención» de `PlatformSettingsPage.tsx` ampliar `retentionFields` e incorporar el [simulador de impacto y la confirmación reforzada](../../despliegue/10-contrato/plan.md#retención-del-outbox-y-simulador-de-impacto) en es/en. Probar solo lectura, motivo, validación, cancelación, conflicto 409, servidor anterior y ausencia de controles de ejecución.

**JP5.** En `src/areas/platform/settings` seguir `pages/PlatformSettingsPage.tsx` y `PlatformSettingsRateLimits.test.tsx`. Agregar lista, detalle, edición y confirmación, cliente, traducciones, dobles MSW y pruebas de interacción. Reusar los estados de `T22R-Tareas`, `T22R-Horario` y sus pares móviles. Explicar impacto antes de ejecutar, bloquear la ejecución mientras se guarda y conservar borradores. Refrescar al abrir, al confirmar o por acción explícita. Sin consultas constantes. Validar lista vacía, solo lectura, solo ejecución, revisión vencida, corte de red, resultado parcial y coincidencia de horario. Si se amplía el listado con obligaciones bloqueadas o se agrega una pantalla, validar el cambio visual antes de implementarlo.

**Texto para el chat de front**

> Una vez publicado JP2, trabajá en JP5 con MSW en paralelo con B13. Conservá el diseño aprobado y sus estados móviles. Mostrá únicamente acciones que autorice el servidor. Guardar y ejecutar son acciones separadas. Probá la pérdida de respuesta y el retorno al mismo resultado. Corré los tests dirigidos, tsc y lint de las rutas propias. No toques el back.

## IA, reportes y MCP

Las cuatro operaciones son de operador de Plataforma. No exponerlas al Asistente de organización, a reportes de empresa ni a MCP. El historial es operativo y restringido. Agregar pruebas negativas de exposición en los inventarios correspondientes. Cualquier delegación futura requiere otra decisión de alcance.

## Pruebas y cierre

**JP6.** Ampliar `Hosting/ScheduledJobClusterTests.cs` y las pruebas de arquitectura de frecuencia y descubrimiento. Dos hosts, una misma ocurrencia, relevo, restauración con ejecución deshabilitada, revisión anterior, módulo retirado, reentrega, caída del broker y caída tras aceptar o tras generar el efecto. Exigir cero efectos duplicados y resultado recuperable. Medir a igual carga y ventana el calendario, el trabajo de negocio y la pantalla por separado. Comparar consultas, latencia, conexiones, filas y crecimiento con y sin opcionales. Sin búsquedas periódicas nuevas. B6 comprueba la versión anterior antes de habilitar edición. I1 agrega traslado real y recuperación entre réplicas en destino.

**JP7.** Actualizar [Plataforma](../../../features/plataforma-legales-y-auditoria.md), manual con capturas reales, QA y guía operativa B5. En F4 reutilizar los pasos 319 de `ajustes-traspaso22-escritorio.json` y `ajustes-traspaso22-telefono.json` en cuatro marcas. La revisión adversarial de datos, permisos, efectos y aislamiento, suites, arreglos y revisión final van una vez con E10 para «Código listo». Contrato, E2E autorizado, galería y recorrido van en «Verificada». Retirar este desglose al integrar su contenido vigente.

**Texto para el chat de comprobación**

> Al terminar JP4 y JP5, ejecutá los casos de JP6 con dobles y dos réplicas locales. Medí el costo marginal sin extrapolar dinero. Prepará JP7 con manual, QA y recorrido reproducible. Coordiná con B6 la convivencia y reservá para I1 lo que exige destino real. Evitá repetir las suites de E10.
