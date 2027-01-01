# E10 · Mensajería por eventos

_Fecha de origen · 2026-12-15_

**Estado:** en curso · Transporte local verificado con proveedores simulados. Quedan la operación en destino (I1–I2), la validación de proveedores y el retiro de las tablas históricas. [Hoja de ruta](../../plan-de-desarrollo.md) · [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md) · [Arranque y copias](../../despliegue/10-arranque-y-copias/plan.md) · [Almacenamiento híbrido](../../almacenamiento/10-almacenamiento-hibrido/plan.md).

## Tareas del back

Para el retiro histórico, cruzar los recibos y las ventanas de reentrega con [R06–R08 y R12](../../almacenamiento/10-historicos/plan.md). Verificar que restaurar un corte no repita un envío ni duplique un agregado.

| Alcance | Resultado local | Verificación |
|---|---|---|
| M1–M2 · Transporte | El productor escribe en el outbox de la base junto con el cambio de negocio. Todas las copias habilitadas escuchan antes de leer. El turno exclusivo del origen dura una página de hasta 64 eventos. Se guarda cada resultado confirmado, incluso ante un corte parcial. | `DispatchTransportTests`, `DispatchHandoverTests`, `DispatchReceiverTests` y `DispatchOutboxMigrationTests`. Índice concurrente con dos copias, relevo tras pérdida de sesión, señal perdida, reintento con identidad estable, linaje y generación. |
| M3–M4 · Efectos | Diez familias instaladas con todos los módulos. RabbitMQ distribuye referencias, PostgreSQL conserva reservas y efectos. El disparo de difusión usa la familia de WhatsApp. El resultado incierto de una llamada externa requiere conciliación. | `DispatchCutoverTests` incluye archivos, cola general, salida, IA, Formularios y WhatsApp. Los ensayos de rutas con consumidores de prueba verifican transporte. Los de adjuntos, drenajes, acciones, difusión y tráfico interactivo verifican efectos con dobles. |
| J1 · Despertares | Se retiraron los dos rescates cada cinco minutos de turnos y medios de WhatsApp y el barrido global de 15 minutos. Continúan la recuperación al arrancar, los eventos y los vencimientos individuales. | `DispatchChatMediaRecoveryTests.cs` y `DispatchTurnTests.cs`. Conservar los controles de negocio de la tabla siguiente. |
| J2 · Mantenimiento | La recuperación del transporte se separó de la retención. La purga de adjuntos de IA avanza aunque falle una página. Se mantienen la revisión de archivos liberados y la conciliación del almacén. | `AssistantRetentionTests` y pruebas de archivos históricos y lotes parciales. |
| J3 · Calendario | 14 tareas con todos los módulos. Hangfire revisa el calendario cada minuto por defecto. Su cola y latidos conservan 30 segundos. El publicador y los receptores no ejecutan SQL periódico para descubrir pendientes. | `ScheduledJobClusterTests`, `ScheduledJobFrequencyArchitectureTests`, medición por roles con dos API y vencimientos con pérdida de una copia. La [administración de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) queda para 319. |
| R1–R3 · Retiro local | Se retiraron las diez escuchas, la ejecución, configuración, generación de código y dependencias de Wolverine. El modo automático exige todas las familias instaladas y rechaza pendientes históricos. | `ForbiddenPackagesTests`, `DispatchLocalCutoverTests.cs`, `DispatchCutoverTests.cs` y `QueueTransportCutoverTests.cs`. La pausa manual respeta obligaciones confirmadas. |
| I1–I2 y RETIRO-BD | Pendientes por destino. El cierre local no autoriza despliegues ni borrados. | Comprobar imagen, dos versiones, efectos y reversión por base antes de retirar tablas en otra versión. |

**Corte.** El [AppHost](../../../despliegue/base-de-datos.md#arranque-de-la-cola-de-archivos-en-aspire) activa las rutas iniciales en desarrollo. En modo manual, configurar la unión de consumidores de las copias y comprobarla antes de habilitar escrituras. Nunca asumir que una ruta pausada vuelve a otro transporte. Ante sobres o archivos anteriores, detener altas y usar el [procedimiento de drenaje con la versión anterior](../../../despliegue/base-de-datos.md#escuchas-de-wolverine-y-reversión-en-el-corte-local). Conservar migraciones, tablas y funciones compartidas. Antes de retirar tablas adaptar el inventario y las guardas de arranque en una versión compatible.

## Qué queda en el calendario

Queda pendiente para [B13 y F8](../../despliegue/10-despliegue/plan.md#b13--gestionar-tareas-de-plataforma-319) separar las operaciones configurables de las obligatorias y mostrar fallos parciales. La verificación de J1–J3 se limita al cambio de transporte, los tres rescates retirados, el mantenimiento de J2 y la agenda local. Implementar el [plazo configurable del Outbox desde el resultado terminal](../10-tareas-de-plataforma/job-01-retencion-del-outbox.md) y conservar la limpieza diaria. Aplicar el [criterio de elección entre RabbitMQ y Hangfire](../10-tareas-de-plataforma/plan.md#criterio-para-revisar-los-demás-jobs) al revisar cada trabajo de la tabla.

El [inventario de trabajos](../../../architecture/trabajos-de-fondo.md#3-trabajos-por-reloj) distingue cron de entrega. Las siguientes comprobaciones pueden consultar la base aun sin usuarios. El [costo fijo de Hangfire](../../../architecture/workers-y-consumo.md) se mide aparte. No agregar sondeos para elegir publicador o buscar eventos pendientes en las colas de RabbitMQ.

| Trabajo | Por qué sigue y qué demostrar antes de retirarlo |
|---|---|
| `files.safety-net` · diario | Los borrados se recuperan por RabbitMQ, al arrancar y en la pasada diaria ([job 9](../10-tareas-de-plataforma/job-09-archivos.md)). Esa pasada también concilia el diario de cargas y se hará configurable. |
| `integrations.feedback-retention` · diario | Limpieza de comentarios, que [se hará configurable](../10-tareas-de-plataforma/job-10-integraciones.md). El aviso de credencial ya sale aparte, a su hora. |
| `whatsapp.template-sync` · diario | [Job 15](../10-tareas-de-plataforma/job-15-sincronizacion-de-plantillas-de-whatsapp.md). Independizar altas y bajas por RabbitMQ antes de habilitar el control de la conciliación con Meta. |

## Qué salió del calendario

La copia anterior mantiene estos horarios mientras conviven las dos versiones.

### Job 11 · Chats esperando

**Retirado el 26/12/2026.** Cada equipo se mira cuando vence su plazo o cambia algo que lo afecta, y lo que se pierde lo retoma el arranque. [Qué vuelve a revisar cada espera y qué falta](../10-tareas-de-plataforma/job-11-chats-esperando.md).

### Job 12 · Difusiones de WhatsApp

**Retirado el 26/12/2026.** Cada espera termina con el aviso de lo que la suelta, y lo que se pierde lo retoma el arranque. Las [reglas de las difusiones](../../../features/whatsapp-plantillas-y-difusiones.md#difusiones) no cambiaron, salvo que una organización suspendida ya no manda. [Quién retoma cada espera, qué se decidió y qué falta](../10-tareas-de-plataforma/job-12-difusiones-de-whatsapp.md).

### Job 13 · Retiro de formularios en WhatsApp

**Retirado el 25/12/2026.** Cada espera la retoma la señal que deja la misma transacción, o quien cierra la respuesta que la retenía. Las [reglas de los Flows](../../../features/whatsapp-flows.md) no cambiaron. [Quién retoma cada espera, qué se decidió y qué falta](../10-tareas-de-plataforma/job-13-retiro-de-formularios-en-whatsapp.md).

## Forma de trabajo y contrato

La fuente de identidades vigentes es `QueuedMessageDefinition` y el catálogo instalado. Validar versión, tipo permitido, cola, origen y organización antes de deserializar o ejecutar. El transporte es interno. Los consumidores usan los servicios de Application, transacciones breves y alcance por organización. Ante un contrato futuro exigir espera acotada y diagnóstico.

En el esquema privado `dispatch` de cada base operativa, el titular se identifica por origen, linaje y generación. Evento con ID, identidad y versión, revisión, clave estable del efecto, organización opcional, clave de reparto obligatoria, cuerpo, fechas UTC de alta, entrega y reintento, estado de publicación y cuarentena. Unicidad por origen, efecto y revisión. Una entrega técnica puede repetirse. El historial por efecto registra reserva, token de intento, vencimiento y cierre independiente de la publicación. Conservar la obligación durante una reentrega concurrente. Las tablas técnicas quedan fuera del modelo de negocio. Sin acceso directo de `mt_app` a datos de otras organizaciones. El rol dueño migra. El validador de la versión anterior exige acceso de `mt_app` a todas las tablas de `messaging`. Mantener separadas las nuevas evita romper el arranque de N. Los permisos del transporte se habilitan únicamente para operaciones probadas.

### Contrato técnico v1

El [contrato de mensajería](contrato-tecnico.md) define el despacho, las reservas y la recuperación. Las entregas lejanas ya se guardan en PostgreSQL hasta un día antes y se reponen por origen ([avisos con fecha](../../../architecture/trabajos-de-fondo.md#avisos-con-fecha)). N2 y MS-BAJA usan el mismo camino y suman su recuperación al arrancar.

## Escala, revisión y verificación

**Pruebas de las ampliaciones aprobadas.** Seguir la [secuencia de las entregas](../../traspasos/22/spec.md#secuencia-de-implementación) sin esperar al corte global. Antes de habilitar cada familia validar productor único, versiones compatibles y recuperación local por identidad de efecto. Para 321 comprobar KAN-667 con dos operadores y para 317 el corte tras guardar y antes de confirmar al contacto. Para 323 probar entrega del corte, clasificación y recibo de captura sin bot ni duplicados. B13/F8 de E10 (319) comparten calendario. En J1–J3 aplicar [la política de tareas de Plataforma](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Asociar el vencimiento a su revisión y comprobar que guardar un horario no ejecuta, una señal anterior no reprograma y dos disparos concurrentes no duplican el efecto. Conservar la exclusión de trabajos obligatorios, el calendario común y el panel técnico de lectura.

**Al integrar KAN-825 en la familia de entrada.** El drenaje actual de M3 permite reanudar pendientes. Antes de habilitar la [revisión humana](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp), verificar corte y vuelta con consumidor anterior, reserva en curso y dos réplicas. Una entrega diferida anterior al apagado no debe generar una respuesta automática. El estado de entrega de un envío anterior sí se concilia. Al perder el broker, recuperar por inventario la revisión ya creada, sin liberar entradas ni resolverlas de nuevo.

**I1–I2 · Repetir en destino las mediciones locales de J1–J3 · KAN-828 y 853–856.** Medir por familia y destino con una copia, con dos y con dos revisiones, sin trabajo. Separar arranque y elección de titular del intervalo estable. Exigir cero consultas periódicas de descubrimiento en las familias migradas. Registrar aparte las comprobaciones de salud, tráfico de protocolo, calendario, reservas y reintentos con vencimiento conocido. Separar las comprobaciones históricas de arranque del costo de Hangfire y el de abrir una pantalla con SSE. El resultado del publicador aislado no acredita reposo integral.

Inyectar un mensaje después del silencio, perder la señal, cortar al confirmar, relevar al titular, desconectar el broker y restaurar con otro linaje. Verificar por efecto el tiempo de recuperación y las obligaciones pendientes, incluida la respuesta fallida de Flow y la difusión que convive con un chat interactivo. Tras restaurar, un inventario explícito recupera pendientes sin repetir aceptados ni liberar inciertos. Probar el camino inverso con un único productor activo. Cruzar DispatchHandoverTests, QueueRecoveryTests y DispatchCutoverTests con el presupuesto de B7.

Completar una vuelta de organizaciones antes de repetir. Evitar que la última página concentre el caudal. Medir planes con altas y reintentos vencidos mezclados y limitar el lote. No retener una transacción SQL durante AMQP o HTTP. La concurrencia efectiva se mide aparte del prefetch. Mantener los contadores operativos sin búsquedas periódicas. Separar los estados encolado, aceptado y entregado. El vencimiento efectivo de difusión es el menor entre el plazo de campaña si existe y el máximo de Plataforma. Pausar lo pendiente para decisión del operador.


### Condiciones de salida a producción

- **B11 y B6.** Antes de aprovisionar, migrar las claves externas `FileDispatch:*`, conexiones `file-*` y roles `file_*` a nombres del transporte común. Conservar secretos, permisos por origen, identidad del nodo y volumen de Aspire. Probar actualización y vuelta con las dos imágenes y datos pendientes. Retirar nombres anteriores cuando la última copia deje de usarlos. Verificar permisos mínimos efectivos de aplicación, publicación y recepción, aislamiento de origen y RLS. Comprobar RabbitMQ 4.4 o posterior con entrega diferida real, persistencia tras reinicio y consumidor habilitado para cada contrato.
- **I1 · Alertas y recuperación.** Leer el estado del cuerpo de `/health` incluso con HTTP 200. Detectar `Degraded`, desconexión y falta de progreso con antigüedad del pendiente vencido, rechazos sostenidos, reintentos agotados y fallidos. Usar telemetría de las operaciones y del broker. Ensayar publicación rechazada con conexión sana, corregir la ruta y verificar que el atraso baje. Medir espera y caudal del pool del receptor por copia con carga mixta antes de ampliar conexiones.
- **I1 · Último turno sin actividad posterior.** Mantener el bloqueo hasta agotar reintentos e interrumpir también entre registrar la revisión y liberar la reserva. Sin nuevas altas, comprobar alerta e identificación del destino, organización, carril y efecto. Resolver la causa, verificar la reserva y conciliar en destino antes de reactivar solo lo pendiente. Confirmar un único efecto y progreso de otra organización. Ante incertidumbre de Meta o IA conservar en revisión.
- **I2 · Datos.** Validar la [retención de eventos y efectos de B13](../10-tareas-de-plataforma/retencion-del-transporte.md) y la recuperación con los respaldos admitidos. Documentar tiempo y costo de restaurar el broker y PostgreSQL. Conservar los cinco contratos por ítem de WhatsApp y Formularios hasta demostrar ausencia de productores anteriores, entregas diferidas, fallidos recuperables y versiones de reversión que los necesiten. Probar el retiro en una versión posterior. Revisar `whatsapp.run-assistant-turn`, `whatsapp.transcribe-chat-audio`, `whatsapp.copy-form-action-notice`, `forms.reconcile-action` y `forms.notify-stalled-action`.

**Validación de destino.** Usar la imagen final, los roles de ejecución y almacenamiento remoto. Repetir con dos revisiones activas. Con varias bases, cuando se retome [E10-H](../../almacenamiento/10-almacenamiento-hibrido/plan.md#en-pausa). Medir ventanas de 10 y 35 minutos, pantallas SSE, margen de conexiones durante el despliegue y apagado con trabajo. Verificar restauración, inventario y [recuperación de un broker perdido](../../../despliegue/base-de-datos.md#pérdida-de-las-colas-con-publicaciones-confirmadas). El registro de confirmación del broker no acredita el efecto en un proveedor. Si se pierde un broker con entregas confirmadas, reconciliar por ID con los procesos detenidos y los scripts actualizados. No reemitir operaciones inciertas.

**Efectos externos.** M3-IA requiere conciliar una respuesta que el proveedor pudo cobrar antes de guardar el resultado. D1–D4 conserva el [contrato de difusiones](../../../features/whatsapp-plantillas-y-difusiones.md#difusiones). Faltan el recorrido de pantalla con la API, dos versiones de emisor y reversión bajo carga respetando la vigencia. No usar campañas reales como prueba. Validar la entrega externa solo con autorización. No habilitar tráfico con rutas incompletas ni trabajo anterior sin conciliar.

**Cierre posterior.** Tras I2 en todos los destinos, preparar una migración compatible para retirar exclusivamente las tablas `messaging.wolverine_*` drenadas. Conservar las migraciones históricas, el esquema y las funciones de enrutamiento. Retirar el control de inventario de `LocalQueueCutover` solo después del último destino. Probar en una copia con trabajo pendiente que el borrado se rechace y verificar arranque, reversión y funciones de enrutamiento. Retirar este plan solo cuando terminen esas comprobaciones.
