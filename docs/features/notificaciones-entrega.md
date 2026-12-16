# Entrega, escala y recuperación

Para investigar la aplicación actual, consultá [trabajos de fondo](../architecture/trabajos-de-fondo.md), [Wolverine](../architecture/wolverine.md), [Hangfire](../architecture/hangfire.md) y [limpieza y retención](../architecture/limpiezas-y-retencion.md). Lo que sigue define las garantías de entrega del [programa N0–N12](../plans/2026-12-15-notificaciones.md). Depende de la resolución de almacenamiento y transporte de E10.

## Tres registros distintos

| Registro | Pregunta que resuelve | Qué sobrevive a un fallo |
|---|---|---|
| Hecho del origen | ¿Qué ocurrió y en qué episodio? | La transición confirmada y su identidad. Una transacción revertida no deja avisos. |
| Obligación de negocio | ¿A quién corresponde avisar, por qué y hasta cuándo? | Ocurrencia, revisión, alcance, destinatario, plazo, reserva, estado y motivo seguro. |
| Entrega técnica | ¿Quién aceptó transportar el encargo y cuál fue el resultado? | Identidad de efecto, referencia de aceptación, intento y resultado confirmado o incierto. |

La señal SSE solo invita a volver a leer. La confirmación del broker significa recepción técnica. La aceptación del proveedor, la entrega al dispositivo, la lectura, el acuse y la resolución del caso son hechos diferentes. Un canal puede desconocer varios de ellos.

## De la operación al proveedor (N2–N3)

1. El origen confirma transición, obligación local y trabajo durable en la misma base. En rollback no hay efecto. La marca de turno se libera por el mecanismo transaccional. La publicación SSE solo sale después del commit.
2. Un consumidor resuelve el ámbito autorizado y fija el destino y su versión. Reclama un lote por vencimiento e ID con reserva y token de intento. El cierre de un intento viejo nunca pisa el del nuevo.
3. Revalida revisión, tarea vigente, permisos, consentimiento, zona, cuota, módulo y plazo. Para escalar coordina el mismo orden de locks del módulo dueño. No retiene locks mientras espera al proveedor.
4. Si la aceptación ocurre en la misma base, registrar obligación aceptada y mensaje en una sola UoW. Si H01/H07 separan los destinos, la autoridad de entrega registra en una transacción local la clave única y el mensaje. Ante repetición con la misma identidad y contenido devuelve la aceptación previa. Ante contenido distinto detiene el efecto y pide conciliación.
5. Guardar la referencia devuelta en otra operación local recuperable. Si se corta la comunicación después del commit receptor, repetir la consulta por clave. Mientras no haya certeza, no crear un segundo envío. Confirmar al transporte solo con conclusión durable o continuación recuperable.
6. Antes de entregar se consulta de nuevo la autorización del destinatario y la validez del destino. Si cambiaron datos protegidos, cancelar antes de salir o producir contenido nuevo bajo otra autorización. Usar contenido mínimo. Una revocación posterior a la aceptación externa no retira el mensaje.
7. Conciliar recibos autenticados con la entrega que los originó. Un recibo tardío se registra una vez y no hace retroceder un estado más cierto. Ante evidencia incompatible, conservar ambos hechos mínimos para revisión.

El `IOutbox` actual requiere una transacción y genera su identificador. Su índice de rotación y `ContinuationOf` no deduplican un `DeliveryId` externo. La aceptación durable entre destinos es un requisito de N3. [ADR 0081](../decisions/0081-almacenamiento-hibrido.md) excluye transacciones distribuidas.

## Qué hacer según el resultado

| Observación | Resultado y operación permitida |
|---|---|
| Falló antes de contactar al proveedor y hay certeza | Reintentar con espera acotada, misma obligación y plazo original. |
| El proveedor confirmó rechazo definitivo | Registrar fallo seguro. Una persona puede ordenar un nuevo intento autorizado. Una alternativa preaprobada exige que el rechazo garantice que no se aceptó el envío. |
| Hubo corte después de iniciar la llamada, venció una reserva externa o no se sabe si salió | «Sin confirmar». Detener repetición, cambio de canal y liberación automática de consumo incierto. Conciliar o revisar. Revisar no vuelve a enviar. |
| Ya existe una aceptación | Recuperar el identificador, comprobar su resultado y evitar otra reserva o mensaje. |
| Se revocó el permiso, se resolvió el caso o venció | Cancelar, omitir o vencer las obligaciones recuperables. Para las ya iniciadas, conservar el resultado real. |
| Se alcanzó un límite | Mostrar alcance y próximo momento admisible. Postergar solo dentro del plazo. Nunca trasladar el consumo a otra organización. |

[ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md) rige también para correo, WhatsApp y adaptadores nuevos. La deduplicación de una obligación local no garantiza que todo proveedor externo ejecute exactamente una vez.

## Tiempo y programación (N2, N3 y N8)

- Guardar el instante UTC, la zona IANA y la regla civil para recurrencias. Resolver con el servicio de zonas del producto. Fecha ambigua, primer instante válido. Hora inexistente, primer instante posterior válido. El período civil mantiene una sola identidad aunque cambie la zona después de ejecutar.
- Al pasar una cita de A a B y volver a A, crear tres ocurrencias distintas. Las dos primeras quedan superadas. El consumidor valida la identidad vigente y el episodio, además de la fecha.
- Una pausa no renueva el vencimiento. Cada cambio funcional genera una revisión. Si una versión reemplaza la anterior cancela sus pasos recuperables. Reanudar no genera obligaciones históricas por defecto.
- Para un resumen, guardar referencias y volver a resolver visibilidad y destino. Quitar lo resuelto, lo vencido y lo que perdió permiso. El resumen vacío no sale. Un atraso técnico consolida como máximo un resumen vigente. La suspensión comercial descarta períodos vencidos durante el bloqueo.
- El vencimiento efectivo es el primero entre la vigencia de Plataforma, propósito, episodio, ventana del canal y autorización. KAN-475 fija la vigencia al encolar. Ningún reintento debe extenderla.

## Escalado vertical y horizontal

| Recurso | Antes de agrandarlo | Con varias copias |
|---|---|---|
| CPU y memoria | Medir serialización, proyección y memoria por lote. Acotar campos, destinatarios y pasos. | Consumidores sin estado local autoritativo. Dividir expansiones por páginas y volver al final del turno. |
| PostgreSQL | Inspeccionar plan de consulta, índices parciales de trabajo activo, filas visitadas, locks, retención y esperas por pool. | Resolver destino una vez por operación. Reutilizar pools acotados por uso y destino. Barrera y versión en cada escritura, incluso SQL directo. |
| Colas | Separar esperas externas de `work` y trabajos largos de cortos. Medir la edad del pendiente más viejo por organización. | `PerOrganizationTurn`, reservas y exclusión por carril. Con Redis caído pueden sobrar sobres. Las restricciones durables siguen mandando. |
| Proveedores | Presupuestar mensajes, costo, velocidad y tiempo de espera por canal y credencial. | Concurrencia compartida y admisión por organización. Un destino lento libera las conexiones locales y no consume todos los lugares. |
| SSE y caché | Agrupar invalidaciones por audiencia y tema. Claves por propietario y generaciones. | Revalidación de sesión y autorización, reconexión y `resync`. Evitar un refresco por destinatario en todos los clientes. |

Para dimensionar, multiplicar hechos por destinatarios elegibles y canales, separar el pico de la media y medir nuevamente con la organización más grande. Ejemplo sintético, 1.000 hechos con 100 destinatarios y dos canales pueden generar 200.000 obligaciones antes de consolidar. Limitar el trabajo por vuelta y guardar la posición, incluso cuando un solo hecho genera miles de filas.

La base de cálculo general de [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md) tiene 21 conexiones con pool por copia más locks. El [perfil opcional B1ms](../despliegue/base-de-datos.md) calcula por separado 33 de 35 sesiones en convivencia. Recalcular el máximo de las dos revisiones, titulares, receptores, locks y herramientas por servidor antes de introducir otra copia o destino. Medir con App y Cache reducidos y un proveedor demorado. Nunca reservar una conexión por regla.

## Transporte y traslado

**Familia sin transferir.** Aplicar [ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md). El trabajo queda en filas. El turno lleva solo los identificadores permitidos. El rescate usa descubrimiento indexado previo de organizaciones con atraso. El límite temporal impide comenzar nuevos ítems y no garantiza un máximo de espera para otra organización.

**Familia transferida.** Aplicar [ADR 0083](../decisions/0083-transporte-rabbitmq.md). Titular único por origen, linaje y generación, escucha antes del drenaje, señal local transaccional y confirmación individual. Los lectores se despliegan antes de cambiar productor. No publicar por ambos caminos ni sondear pendientes técnicos por cron. El calendario crea ocurrencias de negocio y mantiene limpiezas. Ante una señal perdida, reconectar o iniciar recuperación explícita y conciliar. El silencio no demuestra que esté vacío.

**Traslado 3A.** Autorizar antes de informar mantenimiento. Cerrar lecturas, escrituras, caché, SSE y admisión de jobs del destino afectado. Drenar operaciones y reservas. Conciliar incertidumbres o detener el corte. Copiar identidades, claves de efecto, cuotas, versiones, auditoría y obligaciones sin reproducir envíos. Verificar la barrera anterior, cambiar asignación y generaciones, recargar ediciones viejas y retomar lo vigente sin gastar intentos por mantenimiento. Después del primer cambio de negocio en el nuevo destino, volver exige el procedimiento de traslado inverso. Ante restauración, aislar el origen viejo, renovar linaje y conciliar bajas, revocaciones y efectos posteriores al respaldo.

## Operación cotidiana y salida de servicio

El panel previsto distingue atraso de programación, espera de transporte, espera del proveedor y conciliación pendiente. Muestra tasas con período, denominador y datos faltantes. Para investigar, usar identificador opaco de correlación, revisión, motivos seguros y tiempos por fase. Sin destinatarios ni contenido en etiquetas de métricas o logs.

Ante un pico de fallos, detener nuevas admisiones del canal afectado, conservar las obligaciones, confirmar el estado del proveedor, reparar el contrato o credencial y reabrir por lotes bajo cuota. Ante una baja, revocar de inmediato, invalidar suscripciones y completar la limpieza por destino. Purgar también en organizaciones suspendidas o cerradas. La evidencia mínima de deduplicación debe durar el horizonte de reproducción. Una obligación abierta no se borra para vaciar una cola.

Ver [matriz de pruebas y operación](../plans/2026-12-15-notificaciones-verificacion.md).

## Cómo interviene cada control antes de salir (N3–N12)

La decisión se toma con la hora efectiva, la revisión sellada y el contexto vigente. Una comparación desconocida, como la falta de evidencia de consentimiento, no autoriza una salida.

| Orden | Control | Qué hacer si falla |
|---|---|---|
| 1 | Destino actual, autoridad, asignación, generación y barrera de traslado | Detener por mantenimiento sin gastar un intento de proveedor. |
| 2 | Emisor habilitado, módulo, estado de organización y frenos aplicables | Registrar supresión o pausa según motivo. Mantener operativos retiro e identidad. |
| 3 | Revisión, episodio, mandato, audiencia y visibilidad vigente del recurso | Invalidar la intención recuperable. No redirigir automáticamente. |
| 4 | Vinculación, autorización del contacto, supresión transversal, destino y formato | Omitir o volver a revisión. Un retiro posterior invalida cualquier reserva de salida pendiente. |
| 5 | Vigencia, calendario, silencio, agrupación y preferencia | Calcular el próximo instante autorizado. Vencer si queda fuera del plazo. |
| 6 | Límite de frecuencia, saldo, cupo y reserva del costo máximo | Reservar de forma atómica por emisor, sujeto y ventana. Aplazar solo mientras sea admisible. |
| 7 | Adaptador, proveedor, identidad de efecto y resultado previo | Recuperar aceptación o iniciar el primer intento permitido. Ante duda, conciliar. |

La frecuencia se determina sobre la ventana de salida efectiva. Una previsión anterior al horario silencioso no reserva indefinidamente el cupo. Dos campañas de Delta comparten el límite del destinatario en Delta sin consultar el padrón de Bosque. Los topes se fijan en el panel con unidad, vigencia y ámbito. La reserva se confirma al conocer el resultado y se libera solo con evidencia compatible.

### Varias señales para una misma persona

**Agrupación de ráfagas.** Recibir varias actualizaciones del mismo expediente dentro de una ventana corta permite consolidarlas por emisor, asunto, episodio, destinatario y finalidad. La primera llegada fija el máximo de espera. Una actualización posterior no puede posponer indefinidamente la salida.

**Resumen periódico.** Se determina por suscripción y día civil. Puede reunir asuntos distintos del mismo ámbito. Solo incorpora las referencias que aún se pueden consultar. Un aviso urgente no entra en el resumen si su finalidad exige entrega inmediata.

**Interacción y seguimiento.** Las señales de visto, leído, acuse y resolución tienen productores distintos. Un canal sin evidencia de lectura devuelve desconocido. Seguir un objeto no supera una baja del canal. Silenciarlo afecta solo la comunicación que admite esa preferencia.

### Proveedor alternativo y canal alternativo

Primero se evalúan proveedores certificados del mismo canal. Solo después puede considerarse otro canal explícitamente incluido en la revisión. Cada intento revalida costo, remitente, autorización, vigencia y efecto. Una aceptación o una incertidumbre detienen ambas alternativas. Un escalamiento previsto para el caso de ausencia de acuse es otra obligación y conserva su propia condición de salida.

| Canal | Aceptación que se puede registrar | Prueba de retiro o fallo |
|---|---|---|
| Campana | Entrada durable disponible para el período activo. SSE invita a consultar. | Miembro retirado antes de abrir y origen apagado. |
| Correo | Aceptación técnica, rebote, queja y rechazo son resultados distintos. | Dominio suspendido, baja automática y queja posterior a aceptación. |
| WhatsApp | Mensaje propio del módulo y eventos autenticados del proveedor. | Perder plantilla o vínculo, cierre de ventana y baja. |
| Banda interna | Contenido autorizado con vencimiento y referencia de episodio. | Descartar no acusa ni resuelve. |
| Push web | Instalación vinculada y señal sin datos privados. | Cambiar de cuenta entre señal y apertura. |
| Push móvil | Instalación de app registrada y token rotado. | Probar pantalla bloqueada en teléfono y retirar dispositivo. |
| SMS | Segmentos presupuestados, estado del proveedor y baja por el mecanismo del canal. | Un cambio de codificación que supera el presupuesto cancela admisión. |
| Webhook | Evento versionado, autenticado y con identidad de repetición. | Destino retirado, respuesta tardía y evento repetido. |
| Chat | Espacio y canal de equipo previamente registrados. | Una pérdida de pertenencia deja el destino fuera del conjunto elegible. |

### Correo masivo, quejas y bajas

Separar credenciales y capacidad de códigos e invitaciones, avisos operativos y campañas. Exigir identidad de remitente comercial verificada, control de costo y confirmación de autenticación del dominio antes de habilitar el tráfico. Para actualizaciones del mismo incidente, conservar referencias de hilo solo cuando coincidan audiencia autorizada, emisor y destinatario y el canal lo permita.

La pantalla de preferencias permite gestionar el contacto. La baja de un clic para clientes de correo usa otro POST conforme al [RFC 8058](https://www.rfc-editor.org/rfc/rfc8058.html). La política de [Gmail para remitentes](https://support.google.com/a/answer/81126?hl=en) distingue tráfico masivo y mensajes de marketing o suscripción. Probar por separado apertura automática de un GET, confirmación manual y baja automática repetida. Ninguna prueba de retiro se incluye en trazas, registros de proxy ni analítica.

En Argentina, el control previo de publicidad incluye revisar el artículo 27 de la [Ley 25.326](https://www.argentina.gob.ar/normativa/nacional/64790/actualizacion) y el aviso y mecanismo de retiro de la [Disposición 4/2009](https://www.argentina.gob.ar/normativa/nacional/disposici%C3%B3n-4-2009-151221/texto). El responsable del canal debe validar aplicabilidad, textos, vigencia y jurisdicción antes de habilitarlo. Una certificación técnica no acredita por sí misma cumplimiento jurídico.

| Evento autenticado | Decisión |
|---|---|
| Rebote temporal | Guardar motivo y consultar estado del proveedor. Reintentar solo con certeza de que corresponde, dentro del plazo. |
| Destino inválido permanente | Suprimir el destino afectado. Exigir evidencia para una dirección nueva. |
| Queja o retiro | Bloquear admisiones compatibles y propagar la supresión aun con módulo suspendido. |
| Duplicado o señal fuera de orden | Comprobar identidad y conservar la evidencia más completa sin revertir una baja. |
| Resultado contradictorio | Separar la entrega para conciliación y mantener la reserva que siga sin confirmarse. |

## Guía de incidente y recuperación (N12)

1. Abrir el diagnóstico con una referencia opaca y confirmar la fase afectada. Distinguir demora de origen, cola, receptor y proveedor.
2. Aplicar el freno de menor alcance suficiente. Una suspensión de organización y otra del proveedor pueden coexistir. Levantar una no elimina la otra.
3. Identificar obligaciones sin admitir, reservadas, inciertas y aceptadas. Preservar recibos y claves. En restauración, aislar primero la copia antigua y cambiar linaje.
4. Conciliar asignación y posición, restaurar retiros posteriores al respaldo y obtener evidencia del proveedor. Eliminar la incertidumbre o mantener cerrado el subconjunto afectado.
5. Validar lectura, permisos y cupo en un tramo controlado. Comparar efectos únicos y costo por moneda con el período esperado. Reabrir por bloques solo con motivo, permisos e identidad comprobados.
6. Detener otra vez si reaparece la causa. Registrar tiempo de detección, alcance, recuperación y campos pendientes sin publicar contenido personal.

El panel distingue población seleccionada, elegibles, exclusiones, admisiones, aceptaciones, entregas confirmadas, incertidumbres y acuses. La cobertura de un incidente usa organizaciones objetivo como denominador. La tasa de entrega confirmada identifica los canales que reportan entrega. El costo reservado no se suma al costo consumido de la misma obligación. Una comparación de dos audiencias pequeñas no debe revelar a un contacto.

## Carpetas

`Application/Services/Messaging/` administra el despacho. `Infrastructure/Notifications/` implementa los avisos en vivo y `Infrastructure/Queues/` reúne el transporte. La ubicación definitiva de los nuevos registros depende del inventario de E10-H.

## Lo verifica

`LiveNoticesMultiCopyTests` comprueba los avisos en vivo. `ConnectionBudgetTests` y `QueuedMessageFairnessArchitectureTests` controlan restricciones de infraestructura. Las nuevas pruebas de entrega, corte y traslado están especificadas en los planes de N0–N12.
