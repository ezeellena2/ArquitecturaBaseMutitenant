# E10 · Administración de tareas programadas desde Plataforma

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Decisión 319. **Planificación de los 20 jobs cerrada el 2026-12-20.** Inventario y decisiones de producto aprobados. Quedan pendientes la implementación, las pruebas de aceptación y la verificación en destino. Este cierre no autoriza implementar ni desplegar. [Hoja de ruta](../../plan-de-desarrollo.md) · [Plan de E10](../../despliegue/10-despliegue/plan.md#b13--gestionar-tareas-de-plataforma-319).

**Spec:** [Traspaso 22, decisión 319](../../traspasos/22/spec.md) · [Contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) · [Calendario verificado](../10-mensajeria/plan.md).

## Forma de trabajo

JP0–JP7 desglosan la misma entrega de E10. Con el diseño de JP1 aprobado, el contrato de JP2 espera H01 → K1. No necesita Azure. Tras JP2, B13 y F8 trabajan en paralelo con el mismo contrato. B6 prueba la compatibilidad de versiones. I1 comprueba el resultado en destino una sola vez con el resto de E10.

| Paso | Espera | Salida comprobable | Esfuerzo estimado |
|---|---|---|---|
| JP0 · Inventario | T22 y J3 | Hecho para los 20 trabajos del [catálogo](../../../architecture/trabajos-de-fondo.md#3-trabajos-por-reloj). El 13 y el 18 ya salieron del calendario. Cotejar altas y bajas al comenzar. | Revisión estática |
| JP1 · Producto | JP0 | Decisiones aprobadas para los 20 trabajos. [Cotejo de las vistas por tarea](jp1-cotejo-de-tableros.md) completado. Aprobadas las 13 parejas de escritorio y teléfono en Genérico el 23/12/2026. | ½–1 día |
| JP2 · Contrato | JP1 y K1 | Aceptación de datos, rutas, permisos, traducciones, ejemplos y dobles. | 1–2 días |
| JP3 · B13 | JP2 | Política aplicada por evento y recuperada al arrancar. | 2–3 días |
| JP4 · B13 | JP3 | Un solo efecto, resultado consultable y auditoría. Hacer configurable la retención del Outbox, migrar bajas y retenciones a RabbitMQ, evaluar la auditoría diferida de invitaciones y depurar el historial del transporte. | 2–4 días para el primer caso configurable |
| JP5 · F8 | JP2 | Lista, edición, historial y confirmación en paralelo a JP3–JP4. | 2–4 días |
| JP6 · Pruebas | JP4 y JP5 | Verificar fallos, aislamiento y costo local con dos réplicas. | 1–2 días |
| JP7 · B5 y F4 | JP6 | Dejar manual, QA y recorrido listos para el cierre de E10. | ½–1 día |

Estimaciones en jornadas de trabajo para un primer caso configurable, con dobles y sin rediseño. No incluyen esperas de Producto, infraestructura ni validaciones externas. JP7 deja la parte local lista. El hito 319 requiere además CONTINUIDAD por B6. No es requisito para reabrir la cola de Jira.

## Qué verificar al arrancar

Contrastar `ScheduledJobRegistration`, los registros `AddScheduledJob<T>` y la ficha técnica. El catálogo varía por instalación. No restaurar el barrido `platform.background-safety-net`. Distinguir tareas de reloj de los consumidores de RabbitMQ. Mantener Hangfire, el panel técnico de lectura y los horarios de cada organización en su módulo.

**Decisión JP1.** La [matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) fija los controles aprobados por ID. Listar las tareas protegidas instaladas en solo lectura con su motivo. Separar el horario del plazo de conservación y de los eventos que siguen funcionando aunque se apague el lote. El Centro de avisos programará los avisos de credenciales del job 10 por separado de la limpieza de comentarios.

**Diferencias para JP2.** Hoy ninguna tarea está marcada como configurable, el aviso y la purga comparten trabajo y falta la limpieza del historial de RabbitMQ. Omitir tareas ficticias del tablero.

### Horarios desde Plataforma

En cada tarea programada mostrar la última ejecución con su resultado, el horario vigente, la zona horaria y la próxima ejecución en esa zona. Si es de solo lectura, explicar el motivo. En cada tarea configurable permitir editar por separado frecuencia, días, hora y zona según su política. Las limpiezas empiezan con frecuencia diaria salvo la de [copias temporales del Asistente](job-20-copias-temporales-del-asistente.md), que empieza cada hora. Ofrecer ejecución diaria o semanal en uno o varios días elegidos y los intervalos adicionales habilitados para la tarea. Por ejemplo, programar una limpieza los lunes y jueves a las 03:00 de Buenos Aires.

Antes de guardar, mostrar cuándo correría con el cambio. Al confirmar, mostrar la próxima ejecución calculada por el servidor. En modo manual o apagado indicar que no hay próxima ejecución automática. En modo apagado rechazar también la ejecución manual. Para programar solo a demanda, elegir el modo manual cuando esté habilitado. «Ejecutar ahora» requiere permiso y confirmación aparte y conserva el horario. En los avisos por evento, indicar qué los dispara y dónde se modifica el plazo cuando corresponda. Un evento de RabbitMQ no tiene una frecuencia de Hangfire.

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
| Historial de RabbitMQ (pendiente de implementar) | Mantenimiento protegido por destino. Fuera de los 20 jobs actuales. Medir y aprobar su política antes de purgar. Reutilizar el calendario de retención si permite los mismos límites y permisos. |
| Sincronización de plantillas de WhatsApp (job 15) | Permitir configurar la conciliación diaria solo tras independizar los reintentos de altas y bajas. |
| Retenciones con horario editable (16, 17, 19 y 20) | El 16 admite pausa de hasta siete días con reactivación automática. El 17, 19 y 20 admiten desactivación con advertencia, reactivación y ejecución manual confirmada. El intervalo del 20 es de 1 a 24 horas. La vigencia al leer se controla aun con la limpieza detenida. |
| Coordinación de WhatsApp y del Asistente (jobs 13 y 18) | Fuera del calendario desde el 25/12/2026. Se siguen por su evento. |
| Otras tareas de WhatsApp y vencimientos de integraciones | Separar el efecto opcional de las garantías técnicas. No saltear la autorización de una organización, el cupo, el horario o la deduplicación del envío. |
| Módulo ausente, ID desconocido o tarea nueva | Omitir del listado configurable y rechazar ejecución. Incorporar solo con política explícita y prueba. |

**Defectos actuales y retiros.** Los defectos que siguen en el código están en la ficha de cada job. Corregirlos no requiere retirar el barrido. Ningún barrido se retira sin equivalencia, conciliación de pendientes históricos, recuperación, convivencia de dos versiones y reversión sin repetir efectos. Mientras el barrido siga activo, una prueba que lo ejecuta no demuestra el relevo: las pruebas de corte corren con el job deshabilitado.

### Decisiones aprobadas de los jobs 4, 5 y 11

Aprobadas por el dueño el 2026-12-20. La de invitaciones ya está en el código ([ADR 0062](../../../decisions/0062-retencion-de-los-datos-del-ingreso.md)).

| Tema | Decisión |
|---|---|
| Invitaciones pendientes vencidas y revocadas sin vencimiento registrado, también en organizaciones cerradas (jobs 4 y 5) | Registrar primero la auditoría del vencimiento, también en organizaciones cerradas sin exigir que estén activas. Después purgarlas con el plazo del job 5 contado desde el vencimiento, salvo la de quien tiene datos cargados en Formularios (decisión del 2026-12-25). |
| Chats atendidos por el Asistente (job 11) | Avisar solo por chats que esperan a una persona. Un chat que atiende el Asistente no cuenta hasta que lo deriva. Ya está en el código. |

## Contrato · JP2

Cruzar cada ficha con la matriz de K1. Para administrar o ejecutar, verificar en el contrato la exigencia de prueba reciente de segundo factor y cubrir su denegación. Para los simuladores, declarar en H01 el origen, el permiso y la consulta agregada por destino sin exponer identificadores de otras organizaciones. Antes de JP5 identificar dónde se revisa cada caso agotado o incierto y contrastarlo con el diseño aprobado. Un barrido retirado deja de ser programable y ejecutable. Conservar el historial conforme a su retención.

Completar los cuatro endpoints de [K1](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) bajo `/api/platform/scheduled-jobs`. Reutilizar el patrón de `Api/Controllers/Platform/PlatformSettingsController.cs`, `Application/Services/Platform/PlatformSettingsService.cs` y `Domain/Authorization/PlatformPermissions.cs`. Proponer `PlatformScheduledJobsController`, contratos HTTP, modelos y `IPlatformScheduledJobsService`. No aceptar tipo de clase, destino libre, cron ni parámetros arbitrarios.

| Operación | Permiso individual de Plataforma | Entrada y resultado previstos | Prueba |
|---|---|---|---|
| GET listado | Consultar | Devolver ID estable, nombre, módulo, alcance, modos y acciones admitidas, frecuencias permitidas, horario efectivo, zona, última ejecución con resultado y próxima ejecución UTC si existe. Catálogo acotado por instalación. | Sin datos de clientes, sin módulo retirado ni consultas por fila. |
| GET detalle | Consultar | Sumar descripción, impacto, revisión, horario y página de ejecuciones con identificador, origen, solicitante autorizado, fechas, estado y resultado seguro. Cursor por fecha e ID, límite validado y filtro opcional por ejecución. | Dos resultados en el mismo instante, recuperación por ID sin barrer páginas. |
| PUT política | Administrar | Modo, frecuencia, días de semana o intervalo según corresponda, hora civil, zona, revisión y motivo. Para el 16 incluir `pausedUntilUtc` según la [matriz](../../despliegue/10-contrato/plan.md#matriz-por-tarea) y devolverlo en listado, detalle y respuesta. Devolver política efectiva, próxima ejecución UTC si existe y nueva revisión. | Guardar no ejecuta. Rechazar una semana sin días y valores incompatibles. Ante 409 conservar borrador y releer. |
| POST ejecución | Ejecutar | Confirmación, revisión, motivo e `Idempotency-Key`. Devolver 202 con ID y estado de la solicitud aceptada o recuperar la existente. | Reintento, vencimiento coincidente y doble clic dejan un efecto. Una tarea desactivada rechaza el pedido. |

Acceso exclusivo de operador, sin heredar poderes entre permisos. Validar la política y la autorización en el servidor. Prever 400 por entrada inválida, 401/403 por acceso, 404 por ID no disponible y 409 por estado o revisión incompatibles. Usar ProblemDetails y códigos de área como `Platform.ScheduledJob.RevisionConflict`. Recursos es/en y mensajes de conflicto, ejecución pendiente, parcial e incierta. Probar con cuentas B2B, B2C, sin permiso y permiso revocado.

**Almacenamiento.** Proponer en `platform` una política por ID estable con versión y una tabla de ejecuciones con índice por tarea, fecha e ID. Relacionar por ID lógico aunque falte la política o se retire el módulo. Reservar una ocurrencia única por tarea y destino, distinguiendo el intento de su efecto. Conservar el recibo del efecto en el destino de H01. Reutilizar idempotencia, auditoría, retención y outbox. No almacenar cuerpos de mensajes, secretos ni datos de otras organizaciones en el historial. Migración aditiva con dos versiones y prueba de snapshot. Aplicar el plazo del proyecto sin agregar otro reloj de purga.

## Back · B13

JP4 consolida una sola modificación de la función de enrutamiento por versión. Para cada contrato con fecha conocida comprobar recuperación desde el dato de origen tras pérdida de cola, incluso para fechas largas, dos versiones y reentrega. Conservar los efectos aceptados y conciliar los inciertos. No habilitar plazos fuera del horizonte probado. Antes de retirar un barrido, verificar recuperación, aislamiento y reversión. Los arreglos de las fichas que mantienen el horario actual pueden entrar antes de JP4.

- **JP3.** En `Infrastructure/Scheduling` extender el catálogo, `ScheduledJobCatalogSync` y la integración con `ScheduledJobLocks`. Incorporar política de dominio, configuración EF, repositorio, servicio y consumidor de cambio de política. Guardar revisión, motivo, auditoría y evento en la unidad de trabajo. Tomar como referencia `ScheduledJobRegistration.cs` y [trabajos de fondo](../../../rules/trabajos-de-fondo.md). Sin política se conserva el cron original. Reconciliar al inicio y por señal. Ignorar revisiones viejas. Un reinicio no restaura valores descartados. Probar con cambio de zona, hora repetida e inexistente, dos ediciones y evento duplicado.
- **JP3 · Catálogo entre versiones (defecto actual).** Hoy `ScheduledJobCatalogSync` repite `AddOrUpdate` con el cron del código al arrancar y al apagar cada copia, y el catálogo propio pisa al de las demás. Durante un despliegue, una copia vieja vuelve a imponer su horario. Para un horario que cambia en el código alcanza: mientras conviven, el trabajo corre de más, y al salir la última copia vieja queda el nuevo (`ScheduledJobClusterTests`). Hangfire cuenta la próxima pasada desde el cambio, así que la primera del horario nuevo puede tardar hasta un día. Así pasaron el 26/12/2026 a una vez por día los jobs 6, 7, 8, 14 y 17, y a una vez por hora el 20. Para un horario que eligió un operador no alcanza, porque la copia vieja se lo pisaría. Publicar un despliegue antes la lectura de la política persistida: si existe, la copia la aplica y nunca escribe su cron ni reactiva una tarea apagada. El horario del código solo vale para tareas sin política. Prueba en `ScheduledJobClusterTests`: dos catálogos con crons distintos y una política apagada. El resultado no depende del orden de arranque o apagado de las copias.
- **JP4.** Extender `ScheduledJobDispatcher` con aceptación durable e historial, conservando `TenantJobRunner` y la reserva por destino. Agregar lector paginado y pruebas de integración de ejecución. Resolver la coincidencia antes del efecto bajo una reserva corta. Una pausa descarta turnos viejos y respeta los ya aceptados. Distinguir omisión, avance, éxito, parcial, fallo y resultado incierto. Conciliar antes de repetir un efecto externo. Un resultado parcial no debe aparecer exitoso porque el método retornó sin excepción. Probar fallos de un destino sin bloquear los demás.

### Jobs

El índice cubre los 20 jobs. El 4 y el 5 comparten ficha porque la limpieza depende de la auditoría de vencimiento. Cada ficha recoge la decisión, los defectos actuales, los pasos y las pruebas. JP3 y JP4 concentran las reglas comunes.

| Job | Tema | Plan |
|---|---|---|
| Job 1 | Retención del Outbox | [job-01-retencion-del-outbox.md](job-01-retencion-del-outbox.md) |
| Job 2 | Bajas y retenciones por RabbitMQ | [job-02-bajas-y-retenciones-por-rabbitmq.md](job-02-bajas-y-retenciones-por-rabbitmq.md) |
| Job 3 | Retención de identidad | [job-03-retencion-de-identidad.md](job-03-retencion-de-identidad.md) |
| Job 4 | Auditoría de invitaciones vencidas | [job-04-auditoria-de-invitaciones-vencidas.md](job-04-auditoria-de-invitaciones-vencidas.md) |
| Job 5 | Retención diaria de invitaciones | [Limpieza y auditoría de vencimiento](job-04-auditoria-de-invitaciones-vencidas.md) |
| Job 6 | Lecturas de la campana | [job-06-lecturas-de-la-campana.md](job-06-lecturas-de-la-campana.md) |
| Job 7 | Limpieza de contadores vencidos | [job-07-limpieza-de-contadores-vencidos.md](job-07-limpieza-de-contadores-vencidos.md) |
| Job 8 | Limpieza de claves de idempotencia | [job-08-limpieza-de-claves-de-idempotencia.md](job-08-limpieza-de-claves-de-idempotencia.md) |
| Job 9 | Archivos | [job-09-archivos.md](job-09-archivos.md) |
| Job 10 | Integraciones | [job-10-integraciones.md](job-10-integraciones.md) |
| Job 11 | Chats esperando | [job-11-chats-esperando.md](job-11-chats-esperando.md) |
| Job 12 | Difusiones de WhatsApp | [job-12-difusiones-de-whatsapp.md](job-12-difusiones-de-whatsapp.md) |
| Job 13 | Retiro de formularios en WhatsApp | [job-13-retiro-de-formularios-en-whatsapp.md](job-13-retiro-de-formularios-en-whatsapp.md) |
| Job 14 | Limpieza de sesiones de formularios de WhatsApp | [job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md](job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md) |
| Job 15 | Sincronización de plantillas de WhatsApp | [job-15-sincronizacion-de-plantillas-de-whatsapp.md](job-15-sincronizacion-de-plantillas-de-whatsapp.md) |
| Job 16 | Retención de mensajes de WhatsApp | [job-16-retencion-de-mensajes-de-whatsapp.md](job-16-retencion-de-mensajes-de-whatsapp.md) |
| Job 17 | Documentos de Formularios | [job-17-documentos-de-formularios.md](job-17-documentos-de-formularios.md) |
| Job 18 | Avisos de presupuesto del Asistente | [job-18-avisos-de-presupuesto-del-asistente.md](job-18-avisos-de-presupuesto-del-asistente.md) |
| Job 19 | Retención del Asistente | [job-19-retencion-del-asistente.md](job-19-retencion-del-asistente.md) |
| Job 20 | Copias temporales del Asistente | [job-20-copias-temporales-del-asistente.md](job-20-copias-temporales-del-asistente.md) |
| — | Retención del transporte | [retencion-del-transporte.md](retencion-del-transporte.md) |

**Orden de los jobs 13 a 20.**
1. **Arreglos con las frecuencias actuales.** No esperan JP3 ni JP4, y cada uno lleva su prueba de regresión:
   - búsqueda del huérfano del diario del job 19.
2. **Capacidad y recuperación.** La capacidad de los jobs 14, 17 y 20 se mide a mano con `CleanupCapacityTests`, contra lo que junta un día de mil organizaciones. Queda probar el 15 con la pasada apagada. Sumar la revisión visible de los jobs 15, 16 y 18.
3. **JP3 y la matriz.** Después se habilitan los horarios y los modos aprobados.
4. **Retiro de barridos.** El 18 se retiró el 25/12/2026 y queda su revisión visible. El 13 se retiró el mismo día, con sus pruebas sin el barrido, y le queda [borrar una función y comprobarlo en destino](job-13-retiro-de-formularios-en-whatsapp.md#pendiente).

Con los valores iniciales, las ejecuciones programadas de estos ocho jobs bajan de 554 a 29 por día. El 26/12/2026 van 124: falta el job 19, que todavía corre cada 15 minutos. Es una cuenta teórica de ejecuciones de calendario. No mide operaciones SQL, conexiones ni dinero, ni incluye el trabajo por evento ni la actividad interna de Hangfire.

**Texto para el chat de contrato y back**

> Verificá JP1, H01 y K1. Leé la spec 319 y el contrato. Cerrá JP2 con ejemplos de respuesta y conflictos para F8. Tras la habilitación, implementá JP3 y después JP4 por B13, incluida la retención del transporte. Usá el catálogo, los bloqueos y el outbox existentes. Probá cada tarea con test dirigido y build. Señalá al revisor los cambios de permisos, datos, efectos y aislamiento. No modifiques el front ni uses proveedores reales.

## Front · F8

**JP5 · Retenciones.** Mostrar la reactivación del 16 en hora local y su próxima ejecución. Al desactivar 17, 19 o 20 advertir qué datos permanecerán almacenados y qué protecciones siguen activas. Probar edición, confirmación, desactivación y ejecución manual en es/en según la matriz. La bandeja auditada de agotados del 16 y la revisión manual de plantillas del 15 respetan el ámbito y los permisos del módulo. Cotejar sus recorridos y estados con los tableros antes de implementar.

**JP5 · Bajas.** En Configuración editar gracia y recordatorios, mostrar avisos protegidos y simular el borrador sin efectos. En Mi cuenta y Cuentas de Plataforma mostrar plazo y fecha confirmada. Sustituir los 30 días literales de `platformAccounts.json` en es/en. Probar cambios con el diálogo abierto y bajas previas.

**JP5 · Outbox.** En «Privacidad y retención» de `PlatformSettingsPage.tsx` ampliar `retentionFields` e incorporar el [simulador de impacto y la confirmación reforzada](../../despliegue/10-contrato/plan.md#retención-del-outbox-y-simulador-de-impacto) en es/en. Probar solo lectura, motivo, validación, cancelación, conflicto 409, servidor anterior y ausencia de controles de ejecución.

**JP5.** En `src/areas/platform/settings` seguir `pages/PlatformSettingsPage.tsx` y `PlatformSettingsRateLimits.test.tsx`. Agregar lista, detalle, edición y confirmación, cliente, traducciones, dobles MSW y pruebas de interacción. En JP5 tras JP2, cotejar F8 con V2E 17–24 (D57–D64) y sus pares móviles. T22R-Tareas y T22R-Horario aportan los estados de referencia. Cotejar primero en JP1 las diferencias de los 20 trabajos. V7D conserva la navegación actual. Explicar impacto antes de ejecutar, bloquear la ejecución mientras se guarda y conservar borradores. Refrescar al abrir, al confirmar o por acción explícita. Sin consultas constantes. Validar lista vacía, solo lectura, solo ejecución, revisión vencida, corte de red, resultado parcial y coincidencia de horario. Si se amplía el listado con obligaciones bloqueadas o se agrega una pantalla, validar el cambio visual antes de implementarlo.

**Texto para el chat de front**

> Una vez publicado JP2, trabajá en JP5 con MSW en paralelo con B13. Conservá el diseño aprobado y sus estados móviles. Mostrá únicamente acciones que autorice el servidor. Guardar y ejecutar son acciones separadas. Probá la pérdida de respuesta y el retorno al mismo resultado. Corré los tests dirigidos, tsc y lint de las rutas propias. No toques el back.

## IA, reportes y MCP

Las cuatro operaciones son de operador de Plataforma. No exponerlas al Asistente de organización, a reportes de empresa ni a MCP. El historial es operativo y restringido. Agregar pruebas negativas de exposición en los inventarios correspondientes. Cualquier delegación futura requiere otra decisión de alcance.

## Pruebas y cierre

**JP6.** Ampliar `Hosting/ScheduledJobClusterTests.cs` y las pruebas de arquitectura de frecuencia y descubrimiento. Dos hosts, una misma ocurrencia, relevo, restauración con ejecución deshabilitada, revisión anterior, módulo retirado, reentrega, caída del broker y caída tras aceptar o tras generar el efecto. Exigir cero efectos duplicados y resultado recuperable. Medir a igual carga y ventana el calendario, el trabajo de negocio y la pantalla por separado. Para cada job, informar en columnas separadas la actividad propia de Hangfire, las consultas globales de descubrimiento, el trabajo por organización y las llamadas externas. Atribuir cada ahorro a un solo cambio para no contarlo dos veces. Las cifras de pérdidas, duplicados, costos o volumen de los informes son hipótesis hasta medirlas. Medir también la demora larga de RabbitMQ 4.4 en colas quorum (memoria, orden y límite de entregas) y el piso de consultas de Hangfire en reposo. Panel: probar autorización por permiso, auditoría con motivo, revisión, próxima ejecución, resultado parcial y volver a la política anterior sin repetir efectos. Comparar consultas, latencia, conexiones, filas y crecimiento con y sin opcionales. Sin búsquedas periódicas nuevas. B6 comprueba la versión anterior antes de habilitar edición. I1 agrega traslado real y recuperación entre réplicas en destino.

**JP7.** Actualizar [Plataforma](../../../features/plataforma-legales-y-auditoria.md), manual con capturas reales, QA y guía operativa B5. En F4 reutilizar los pasos 319 de `ajustes-traspaso22-escritorio.json` y `ajustes-traspaso22-telefono.json` en cuatro marcas. La revisión adversarial de datos, permisos, efectos y aislamiento, suites, arreglos y revisión final van una vez con E10 para «Código listo». Contrato, E2E autorizado, galería y recorrido van en «Verificada». Retirar este desglose al integrar su contenido vigente.

**Texto para el chat de comprobación**

> Al terminar JP4 y JP5, ejecutá los casos de JP6 con dobles y dos réplicas locales. Medí el costo marginal sin extrapolar dinero. Prepará JP7 con manual, QA y recorrido reproducible. Coordiná con B6 la convivencia y reservá para I1 lo que exige destino real. Evitá repetir las suites de E10.
