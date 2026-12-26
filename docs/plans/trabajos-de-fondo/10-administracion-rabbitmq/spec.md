# IMPORTANTE - ADMINISTRACIÓN RABBITMQ

**Estado:** pendiente · ARQ de E10, 2026-12-20. [Plan con alcance aprobado](plan.md). Diseño en revisión. Sin autorización de desarrollo, infraestructura ni despliegue.

## Qué leer

- [Índice del área](../README.md), [inventario](../../../architecture/trabajos-de-fondo.md), [RabbitMQ](../../../architecture/rabbitmq.md), [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md) y [procedimientos por origen](../../../despliegue/base-de-datos.md). [Mensajería E10](../10-mensajeria/plan.md) conserva la responsabilidad técnica.
- [Decisión 319](../../traspasos/22/spec.md), [Tareas JP](../10-tareas-de-plataforma/plan.md), [K1](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma), [entrega y obligaciones](../../../features/notificaciones-entrega.md), [N12](../../notificaciones/etapas/n12-operacion/spec.md), [Auditoría](../../auditoria/spec.md) y [límites](../../../operations/auditoria-tecnica.md#límites-aprobados).
- [Matriz por operación](../../../guides/nuevo-desarrollo.md#matriz-por-operación), [accesos](../../../rules/permisos.md), [aislamiento](../../../rules/multitenancy.md), [módulos](../../../rules/modulos.md), [trabajos](../../../rules/trabajos-de-fondo.md) y [dos versiones](../../../decisions/0060-dos-versiones-conviven.md).

## Qué se construye

Un operador de Plataforma puede contestar «¿qué se frenó, desde cuándo, a quién le toca y qué sería seguro hacer?». Primero se entrega lectura. Cada dato distingue fuente, cobertura, instante de observación y unidad. Después se habilitan intervenciones por operación y ámbito, solo con evidencia. En P1 el caso se limita a la evidencia ya disponible. El operador nunca elige una cola física para resolver un caso.

## Pantallas

| Tablero | Qué muestra |
|---|---|
| Aprobados: T22R-Tareas y T22R-Horario, con sus pares móviles | Referencia de calendario de 319. Mantener su contrato. |
| Aprobados: NA-Operacion y NA-Operativa, con sus pares móviles | Referencia de Incidencias de Plataforma en N12. No acredita implementación. |
| A revisar: ARQ-Resumen, ARQ-Colas, ARQ-Operacion, ARQ-Salidas, ARQ-Diagnostico y sus pares M- | Primera entrega. Resumen global, ámbito y motivo, listado, tres casos, evidencias por salida, diagnóstico y pérdida de medición. |
| A revisar: ARQ-Revisar, ARQ-Confirmar y sus pares M- | Segunda entrega. Lote L17, evidencia insuficiente, selección, confirmación, conflicto y resultado simulado. |

**Estudio.** En el front, abrir `docs/design/estudio/ARQ-Trabajos/canvas.json` con el Estudio y elegir Probar. Recorridos `docs/design/recorridos/arq-escritorio.json` y `arq-telefono.json`. Empezar en ARQ-Resumen para probar el acceso, en ARQ-Colas para ver la consulta ya autorizada o en ARQ-Revisar para simular la segunda entrega. Usar Estados para cambiar de situación. Genérico, Nexobyte, Tower Travel y Del Sud pendientes de aprobación visual. Los ejemplos son ficticios. El menú muestra el contexto de Plataforma, sin implementar destinos ajenos al flujo.

**Navegación aprobada.** Administración → Trabajos → Colas (`/plataforma/trabajos/colas`). Una sola entrada para Trabajos. Tareas conserva su anfitrión y muestra cuándo corre Hangfire. Colas explica dónde se detuvo una función. Outbox es el filtro «Salidas» de la misma vista para correos y WhatsApp. Incidencias abre el caso de Comunicaciones en N12. Consumo abre la medición disponible del área con su permiso, nunca estima importes con mensajes. Auditoría muestra intervenciones con `platform.audit.read`. Mostrar enlaces solo para destinos instalados y autorizados. Hasta entonces, dar la explicación y el responsable sin botones inertes. No trasladar vigencia ni retención de Configuración.

### Vista de ejemplo

**Datos ficticios · propuesta de lectura · 20 dic, 14:32 (Buenos Aires)**

> **Trabajos / Colas**　　[Actualizar]  
> **Requieren atención**　Todas　Salidas　Diagnóstico técnico  
> Organización Norte · Últimas 24 h · Todas las funciones  
> Última consulta 14:32 · RabbitMQ sin medición · Datos de la aplicación disponibles

| Función | Qué pasó | Desde hace | Responsable | Próximo paso |
|---|---|---:|---|---|
| Difusiones · D42 | Venció la ventana · 3 pendientes | 12 min | Comunicaciones | Ver destinatarios |
| Presupuesto de IA · A08 | Falta un destinatario habilitado | 8 min | Administración | Ver condición |
| Archivos · L17 | 98 de 100 eliminados · 2 pendientes | 3 min | Almacenamiento | Ver lote |

> **D42 · Ventana vencida**　[Volver a resultados]  
> 10 destinatarios · 6 aceptados por Meta · 1 incierto · 3 pendientes. Entrega al teléfono desconocida.  
> 14:15 se programó → 14:16 RabbitMQ confirmó → 14:16 terminó el disparo → 14:20 venció la ventana.  
> **Qué hacer**　Conciliá la salida incierta. Los tres pendientes necesitan otra programación en Difusiones.  
> [Ver salidas]　[Detalles técnicos]　Última actualización del caso 14:20.

Muestra objetivo con las correlaciones futuras disponibles. La lista agrupa por función y caso con prioridad a incidentes y antigüedad, sin sumar unidades. En 390 y 320 cada fila es una tarjeta con estado textual y una acción «Ver». El detalle ocupa la pantalla, conserva título, cobertura y retorno a filtros, página, posición y foco. El ejemplo de teléfono empieza con «Difusiones · D42 / Venció hace 12 min / 3 pendientes · 1 incierto / Ver». Al volver, anunciar cambios. Diferenciar vacío verificado, carga, parcial, fuente vieja, sin permiso, módulo ausente y error con reintento manual. Teclado, lector, contraste y es/en. Sin depender del color.

## Contrato

Rutas propuestas bajo `/api/platform/dispatch`. Solo `Access.Platform`, HTTPS y `HasPlatformPermission`. Para R3–R4 y A6 con organización, solicitar al entrar un motivo operativo de catálogo y enviarlo en `X-Operation-Reason` en cada lectura, sin incluirlo en URL ni logs. En A0 y órdenes usar `reasonCode` en el cuerpo y vincularlo a la previa. No autorizar un ámbito con solo conocer su referencia. Los sufijos de permiso de la matriz llevan prefijo `platform.dispatch.`. No heredar acceso desde Configuración, Tareas, operadores o Auditoría. Referencias opacas resueltas en servidor, sin nombres de servidor, rutas de almacenamiento, texto libre de proveedores ni identificadores de personas. Fecha UTC con Z y presentación local.

| Operación | Solicitud | Respuesta |
|---|---|---|
| R1 · GET `/functions` | `destinationRef?` autorizado, predeterminado local | 200 catálogo de funciones con responsable, módulos, contratos/versiones, familia, ayudas, disponibilidad y capacidades efectivas |
| R2 · GET `/health` | `destinationRef, family?, after?` | 200 por familia, ruta, colas físicas visibles, esperado y observado, causa, última muestra, cobertura y siguiente cursor |
| R3 · GET `/operations` | `destinationRef, scopeRef, fromUtc, toUtc, function?, state?, layer?, reference?, after?, take?` | 200 página de casos, siguiente cursor y cobertura por fuente. `layer=outbox` acota salidas |
| R4 · GET `/operations/{id}` | `scopeRef, section=timeline/members/outputs, after?, take?` | 200 cabecera, versión, evidencias ordenadas, página de la sección, acciones elegibles con restricciones y destinos habilitados |
| A0 · POST `/operations/{id}/preview` | `scopeRef, action, version, reasonCode, memberRefs?, evidenceRef?` | 200 simulación sin efectos, elegibles y excluidos por motivo, reservas, vencimientos, orden afectado, versión, huella y caducidad |
| A1–A5 · POST `/operations/{id}/orders` | entrada A0 más `confirmation, previewRef` e `Idempotency-Key` | 202 `orderId, status, version, acceptedAtUtc`. Solo para acciones propias. Para N12 navegar a su contrato |
| A6 · GET `/orders/{orderId}` | `scopeRef, after?, take?` | 200 pendiente, aplicada, parcial, rechazada o en revisión, motivos y estado de cada unidad. Actualización explícita |

Cada fila incluye `ref, function, unit, state, sinceUtc, dueAtUtc, updatedAtUtc, attempts, reasonCode, owner, nextStep`. Cada bloque lleva `source, observedAtUtc, coverage` (completa, parcial, anterior, desconocida). Desconocido es nulo con causa, nunca cero. Ejemplo ficticio de R4 — `{"ref":"D42","unit":"recipient","state":"expired","version":"v7","counts":{"accepted":6,"uncertain":1,"pending":3},"coverage":"complete"}` (extracto). No enviar detalles ocultos. Orden estable por prioridad, fecha y referencia, cursor ligado al filtro y alcance, 10 por defecto con tamaños admitidos. Cronología por fecha e ID. Período acotado por política de Plataforma. Sin exportación masiva.

Validar filtros, ámbito cerrado, pertenencia de cada miembro, cuotas generales por IP e identidad vigentes y versión en servidor. ProblemDetails traducido con `code` y `traceId`. 400 `Platform.Dispatch.InvalidFilter` o `InvalidSelection`, 401 sin sesión, 403 sin facultad, 404 `Platform.Dispatch.NotFound` para ajeno o retirado, 409 `General.ConcurrencyConflict` o `Platform.Dispatch.ReconciliationRequired`, `PreviewExpired`, `IncompatibleVersion`, 429 cuota, 503 `Platform.Dispatch.SourceUnavailable` si la fuente imprescindible falla. Los sufijos propios usan `Platform.Dispatch.`. Una fuente técnica opcional caída permite 200 parcial sin autorizar efectos. Sin reintentos automáticos de órdenes con clave nueva.

## Datos

### Identidades y estados

- **Trabajo** — caso del dueño con clave opaca, revisión de negocio y ámbito. Separar ocurrencia de calendario, señal de drenaje, evento y obligación por miembro. Usar en servidor origen + linaje + evento y clave de efecto + revisión. Controlar generación del titular al publicar. Una continuación o reentrega conserva el vínculo. No repartir el largo de una cola compartida entre organizaciones.
- **Transporte** — `dispatch.dispatch_events` conserva inserción, entrega mínima, confirmación, reintento y cuarentena. Programado por reloj pertenece a Tareas. Diferido hasta `delivery_at` no está atrasado. Sin confirmación no implica que el broker nunca lo recibió. Listos y sin acuse son muestras físicas. No identifican qué operación está en una cola. `failed.*` incluye rechazos técnicos, incluso referencias inválidas sin caso.
- **Ejecución** — `dispatch.dispatch_effects` distingue `ready`, `sending` con reserva, `not_before` para demora, reintento con intentos, `done`, `failed` y `review`. Reserva vencida requiere comprobar efecto. La cuarentena del publicador es distinta del fallo definitivo del consumidor. No inferir reintento de negocio de un aplazamiento técnico. Un efecto terminado puede limitarse a crear otras obligaciones.
- **Salidas** — [OutboxStatus](../../../../src/ArquitecturaBaseMultitenant.Domain/Messaging/OutboxStatus.cs) distingue `Pending`, `Sent`, `Failed`, `Cancelled` y `Uncertain`. Desglosar reserva y próximo intento con los campos de la salida, vencimiento con `OutboxMessage.ExpiredCode`. Conservar el recibo de aceptación y el cierre de `OutboxSettlementNotifier`. WhatsApp y `FormEmailDeliveryObserver` son precedentes de consolidación por dueño. Sin recibo individual, un drenaje exitoso no basta.
- **Resultado** — en el dominio distinguir pendiente, reservado, vencido, cancelado, fallido definitivo, incierto, aceptado y, solo con evidencia posterior, entregado o leído. Contar una vez por obligación vigente y miembro, aunque haya varios canales o intentos. Mostrar el desglose por canal aparte. En discrepancia preservar evidencias y bloquear repetición. Totales solo de conjuntos completos o de un resumen transaccional verificado. Sin correlación, mostrar capas separadas.
- **Persistencia propuesta** — reutilizar índices y lecturas acotadas del dueño. Si falta correlación, registrar referencias mínimas al crear la obligación y al consolidar, en la transacción local. Para listas entre dominios proyectar solo cambios de estado con identificador único por ámbito, caso y miembro, revisión creciente y código seguro. Sin duplicar cuerpos ni hacer doble publicación. Reconstrucción inicial autorizada por páginas con marca de avance y conciliación de cambios concurrentes. Señalar «historial parcial» hasta verificar. Respetar [retención del transporte](../10-tareas-de-plataforma/retencion-del-transporte.md) y del Outbox. No eliminar pruebas de aceptación, incertidumbres, claves de deduplicación ni miembros abiertos.

### Tres recorridos reales

1. **Difusión vencida.** `WhatsAppBroadcastTriggerIssuer` crea `whatsapp.trigger-broadcast`. `DispatchPublisher` publica la referencia en `dispatch.whatsapp`. `DispatchReceiver` reserva y `WhatsAppBroadcastTriggerService` llama a `PauseNextAsync` y `DispatchNextAsync`. `WhatsAppBroadcastQueueWriter` relaciona destinatario y salida. El drenaje `messaging.drain-outbox` es otra señal, compartida, que consume `OutboxDrainService`. `OutboxDeliveryProcessor` y `OutboxDispatchService` separan envío y cierre de la reserva. `WhatsAppDeliveryObserver` y `WhatsAppBroadcastSettlementWriter` consolidan la respuesta. Si coincide la revisión, la ventana venció y la salida expiró esperando aceptación, vuelve a pendiente y la campaña queda pausada. No tocar aceptados ni tratar una reserva como retirada. Falta una lectura común con el motivo, la secuencia y la evidencia por destinatario. Sigue el respaldo de cinco minutos hasta [J12](../10-tareas-de-plataforma/job-12-difusiones-de-whatsapp.md). Reprogramar corresponde a Difusiones.
2. **Presupuesto sin destino.** `AssistantBudgetNotifier.StageAsync` registra la alerta al 80 o 100 % por mes y financiación. Sin destinatarios, `EnqueueAsync` vuelve sin marcar ni enviar. No hubo publicación de recuperación, consumo ni aceptación. Hoy `AssistantBudgetAlertJob` reintenta cada diez minutos. Con destinos encola correo y marca el encolado, sin conservar en esa marca el resultado por persona. [J18](../10-tareas-de-plataforma/job-18-avisos-de-presupuesto-del-asistente.md) prevé señales de alta y cambio en `work` por el mismo publicador, consumidor del Asistente con `RetryAsync` y vínculo por destino vía observador antes de purgar. Sin destino termina la señal y espera un cambio pertinente. Respetar el menor plazo entre mes y Outbox. Hasta instrumentar la causa, una marca vacía sola significa «sin encolado confirmado».
3. **Archivos.** `StoredFileWriter` libera y el transporte registra `files.delete-stored-files`. El mismo publicador envía a `dispatch.files`. `StoredFileCleanupService` consulta liberados del dueño, elimina original y miniatura, confirma las filas exitosas y propaga el primer error. Cruzar `dispatch.file_members` y `dispatch.file_history`. Si 98 terminaron, revalidar los otros dos, sin deducir de una fila ausente cuál operación borró cada objeto. Falta evidencia durable por pieza para distinguir original eliminado de miniatura fallida tras un corte. Guardar por pieza la respuesta saneada del almacén o la ausencia comprobada, sin exponer claves físicas. [J9](../10-tareas-de-plataforma/job-09-archivos.md) conserva por ahora rescate horario y propone separar conciliación del diario. Para [J19](../10-tareas-de-plataforma/job-19-retencion-del-asistente.md), `assistant.retention`, verificar [ADR 0075](../../../decisions/0075-archivos-en-el-nucleo.md). El audio de Empresa ya usa liberación del núcleo. Está aprobado y pendiente migrar los demás adjuntos a `FileId`. La selección diaria seguirá en Hangfire. Solo el último uso liberado despierta el borrado por `files`. Hasta completar J19, separar históricos y ámbitos Personal, Empresa y Plataforma. No atribuir a esta cola los adjuntos del circuito anterior.

## Pasos

1. Abrir la lista autorizada, elegir ámbito y síntoma. Ver última evidencia, atraso desde el vencimiento aplicable y fuente faltante. Abrir el caso y seguir la cronología hasta la obligación individual. Volver sin perder la búsqueda.
2. En lectura recomendar esperar, corregir un prerrequisito, escalar o conciliar. En acciones, volver a leer y simular. Selección explícita y acotada de miembros de una sola función y ámbito. Nunca «todos los resultados». Confirmar motivo de catálogo, cantidades y consecuencias, con reautenticación vigente para operaciones sensibles.
3. Guardar orden, actor, motivo, alcance, huella, versión, antes y después, resultado y referencia de auditoría sin contenido. Una unidad de trabajo por escritura, bloqueo de caso y miembros en orden estable, relectura y comparación, restricción única por intención y efecto. Conservar respuesta por clave, rechazar reutilización con otro cuerpo y reautorizar incluso al repetir. Confirmar orden y señal juntas. No esperar servicios externos dentro de la transacción.
4. Revalidar al ejecutar cada miembro, antes del efecto y antes de entregar el resultado. Una revisión nueva invalida la previa. Dos operadores sobre la misma versión producen una transición y un 409. Si se corta la respuesta recuperar por la misma clave. No deshacer un efecto externo aceptado.

| Acción posterior | En vuelo, diferidos y orden | Acumulación, recuperación y reversión |
|---|---|---|
| A1 Revisar | Abrir caso, registrar responsable y motivo. No cambia reservas, entregas ni prioridad | No retiene el trabajo. Cerrar o reasignar con versión deja historial |
| A2 Conciliar | Consultar recibo verificable del dueño fuera de locks. Con reserva vigente esperar. Sin prueba concluyente conservar incertidumbre y bloqueo del sucesor ordenado | Consolidar aceptación o ausencia probada, sin enviar. Corregir con nueva evidencia y auditoría. Una consulta sin resultado no prueba rechazo |
| A3 Recuperar | Solo miembro vigente, liberado o fallo recuperable comprobado, sin reserva, aceptación ni duda. Respetar demora, orden, revisión, permisos e idempotencia del dueño | Despertar por el flujo normal una vez. Limitar por turnos. Cancelar antes del reclamo cuando el dominio lo admita. Tras el reclamo, conciliar. Piloto solo Archivos tras J9 |
| A4 Pausar | Barrera durable por función y ámbito en el dueño antes de reservar, también al vencer diferidos. No detener la familia. Terminar reservas tomadas y marcar «pausando» hasta conciliarlas | Admitir y conservar obligaciones con vencimiento original, detener nuevas tomas. Una referencia recibida se confirma solo con pendiente durable recuperable. Sin bucle de reencolado. Mostrar acumulación y límite operativo. Inversa A5 |
| A5 Reanudar | Quitar barrera por revisión y emitir señal transaccional de continuación. Respetar diferidos futuros y precedencia por clave, sin prometer orden global | Drenar por páginas y turnos entre organizaciones. Excluir vencidos, inciertos y aceptados. Ante saturación volver a A4 sin perder el avance |

Si se alcanza el límite seguro de pendientes o se compromete una obligación urgente, alertar y bloquear nuevas pausas. Exigir intervención del dueño sin descartar trabajo ni levantar la pausa de forma implícita. A4 y A5 requieren que todos los productores y consumidores respeten la barrera, incluidas rutas directas y clientes anteriores. Si falta una versión compatible o una continuación durable, bloquear la acción. Mismo control para A1–A3 y órdenes en curso al revertir. En Comunicaciones usar exclusivamente `freeze`, `reconcile`, `resume` y `orders` de N12 con su alcance y confirmación, sin segundo mando. Una pausa de `dispatch.routes` impide altas y puede abortar la operación de origen. Queda en el procedimiento técnico. Ni la pausa ni reanudar habilitan cobros, reprograman difusiones o amplían plazos.

## Aceptación de contrato

### ARQ-01 · Separación

**Cambio.** Agregado

**Prueba.** Abrir desde Plataforma para organización A y empresa A1. Sustituir ámbito, cursor y miembro por B o A2. Revocar durante la consulta y durante la orden. Probar acceso Personal, Empresa y credencial MCP.

**Resultado exigido.** 404 ajeno, 403 sin permiso, ninguna filtración por totales, caché, enlaces o mensajes. Trabajo aún no autorizado detenido. Sin herramientas disponibles ni resultados tras revocar.

### ARQ-02 · Diagnóstico

**Cambio.** Agregado

**Prueba.** Con dos copias, añadir un contrato de prueba y apagar una escucha prevista, desconectar otra y retirar un módulo. Simular plugin ausente, cola huérfana, ruta errónea, alerta sin destinatario, diferido futuro y atraso real.

**Resultado exigido.** Alta sin edición de interfaz. Diagnósticos distintos, sin falsos ceros ni atribución del atraso a otro ámbito. Señal perdida con conexión sana queda como cobertura limitada. Recuperación explícita sin otra alta.

### ARQ-03 · Continuidad

**Cambio.** Agregado

**Prueba.** Cortar antes y después de confirmación, perder titular y reentregar. Repetir con broker vacío aislando el anterior, y con linaje divergente. Simular aceptación externa sin respuesta y campaña vencida.

**Resultado exigido.** Retoma sin actividad adicional al reconectar con disco sano. Pérdida confirmada exige conciliación controlada. Divergencia detiene la operación. Cero envíos o cargos duplicados. Mantener inciertos y pendientes separados.

### ARQ-04 · Intervención

**Cambio.** Agregado

**Prueba.** Dos operadores compiten por el mismo lote parcial, doble clic, respuesta perdida, caducidad y cambio de versión. Pausar con reservas y diferidos, reanudar sin tráfico nuevo y revertir.

**Resultado exigido.** Un resultado por intención, conflicto del competidor, ningún activo borrado ni éxito repetido. El otro ámbito progresa. Acumulación recuperable y orden por clave. Versión incompatible inhibe la intervención.

## Acciones del asistente

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| R1–R2 catálogo y salud | Plataforma · núcleo · `read` | Excluida, revela infraestructura | Solo panel técnico, sin dataset | Excluido, sin ámbito organizacional | ARQ-01/02 · B1 |
| R3–R4 casos y salidas | Plataforma · dueño instalado · `read` + `inspect` | Excluida, trazas privilegiadas | Solo evidencia operativa, sin reporte transversal | Excluido por aislamiento | ARQ-01/03 · B2 |
| A0 y A6 previa y seguimiento | Mismo ámbito y permiso de la acción | Solo operador, expone impacto | Sin lectura IA ni reporte | Sin delegación | ARQ-01/04 · B3 |
| A1–A2 revisar y conciliar | Dueño vigente · `inspect` + `review` o `reconcile` según acción | Excluidas por autoridad humana, confirmación explícita | Solo caso y auditoría | Sin delegación | ARQ-01/04 · B3 |
| A3 recuperar | Archivos · `inspect` + `recover` | Excluida por efecto irreversible, confirmación reforzada | Sin dataset de órdenes | Sin delegación | ARQ-03/04 · B4 |
| A4–A5 pausar y reanudar | Función adherida · `inspect` + `pause` o `resume` respectivamente | Excluidas por impacto operativo, confirmación reforzada | Sin reporte | Sin delegación | ARQ-01/04 · B5 |

Todas las acciones propias requieren además `read` y alcance operativo explícito. El acceso a miembros requiere además autorización del dueño para ese uso. Cada destino enlazado reautoriza con sus permisos. Organización nula es un ámbito separado de Plataforma. No usarla como comodín. Resolver asignación autorizada de destino, organización y empresa en servidor. Para acceder a una organización usar [PlatformActionGuard](../../../../src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformActionGuard.cs) con permiso explícito, motivo validado y `SecurityEvent` confirmado antes de `ITenantScope.Enter` sin transacción abierta. Usar `EnterBusinessAsync` para excluir ámbitos personales. Registrar la decisión y la ejecución con [auditoría](../../../rules/auditoria.md) dentro de sus límites de escritura. Conservar RLS, separar rol de diagnóstico con proyecciones mínimas de roles de transporte y propietario. Sin acceso al contenido personal ni a tablas brutas desde el navegador.

## Qué verificar al arrancar

K0 contrasta el [corte y las fuentes](plan.md#k0--punto-de-partida) con el catálogo instalado, las migraciones de J9/J12/J18, el avance de J19, el contrato N12 y la visibilidad técnica real. Conservar capacidades ausentes como tales.

## Decisiones tomadas

Vigentes la separación calendario y eventos, la entrega al menos una vez, la decisión 319 y las restricciones del operador. El 20/12/2026 se aprobaron lectura funcional, resumen técnico global con un único ámbito autorizado para cada detalle, y revisión, conciliación y recuperación selectiva de Archivos en una segunda entrega. A4 y A5 quedan como alternativas pendientes. El contrato de permisos es una propuesta técnica. La revisión visual está abierta.

## Fuera de esta etapa

Administración pública del broker, inspección de cuerpos, purga, edición de rutas, publicación libre, reenvío de fallidos en masa, recuperación de desastres desde pantalla, duplicación de Tareas y N12, cambios a los jobs o al despliegue.

## Cómo se cierra

Aplicar los dos hitos y las verificaciones del [plan](plan.md). La aceptación de lectura no habilita escrituras.

## Requisitos previos

Aprobación visual por fase, contrato estable, pruebas de permisos y correlación. Producción depende de E10. Acciones dependen de los controles del dueño y de ambas versiones compatibles.
